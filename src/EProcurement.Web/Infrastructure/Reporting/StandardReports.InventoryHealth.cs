using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure.Reporting;

/// <summary>Phân loại ABC theo giá trị tiêu hao và nhận diện hàng chậm luân chuyển (thuần để kiểm thử)</summary>
public static class InventoryHealth
{
    public record Usage(int ItemId, decimal UsageValue, decimal StockValue, decimal StockQty, DateTime? LastIssue, decimal UsageQty);

    /// <summary>A: nhóm hàng chiếm 80% giá trị tiêu hao lũy kế, B: 15% tiếp theo, C: còn lại (kể cả hàng không tiêu hao)</summary>
    public static Dictionary<int, char> Abc(IEnumerable<Usage> rows)
    {
        var list = rows.OrderByDescending(r => r.UsageValue).ThenBy(r => r.ItemId).ToList();
        var total = list.Sum(r => r.UsageValue); var res = new Dictionary<int, char>(); var run = 0m;
        foreach (var r in list)
        {
            var before = total == 0 ? 1 : run / total;   // xếp theo phần trăm lũy kế trước khi cộng dòng này
            res[r.ItemId] = r.UsageValue <= 0 ? 'C' : before < 0.80m ? 'A' : before < 0.95m ? 'B' : 'C';
            run += r.UsageValue;
        }
        return res;
    }

    /// <summary>Số ngày không xuất tính đến <paramref name="asOf"/>; null = chưa từng xuất</summary>
    public static int? IdleDays(DateTime? lastIssue, DateTime asOf) => lastIssue is DateTime d ? Math.Max(0, (asOf.Date - d.Date).Days) : null;

    public static string Bucket(int? idle, int trackedDays) => idle switch
    {
        null when trackedDays < 90 => "Mới theo dõi",
        null => "Chưa từng xuất",
        > 365 => "Trên 365 ngày",
        > 180 => "181–365 ngày",
        > 90 => "91–180 ngày",
        _ => "Trong 90 ngày"
    };
}

public partial class StandardReports
{
    /// <summary>
    /// Sức khỏe tồn kho: ABC theo giá trị tiêu hao trong kỳ, hàng chậm / không luân chuyển (theo ngày xuất gần nhất tính đến cuối kỳ),
    /// vòng quay tồn kho. Giá trị theo giá vốn bình quân; lọc theo nhóm hàng.
    /// </summary>
    private async Task<ReportResult> InventoryHealthAsync(ReportFilter f)
    {
        var r = New("inventory-health");
        var val = await StockValuation.LoadAsync(_db);
        var pols = await _db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive).Select(p => new { p.CompanyId, p.ItemId, p.TrackFrom }).ToListAsync();
        var itemIds = pols.Select(p => p.ItemId).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id) && (f.CategoryId == null || i.CategoryId == f.CategoryId))
            .Select(i => new { i.Id, i.Code, i.Name, i.Unit, Cat = i.Category!.Name }).ToDictionaryAsync(i => i.Id);
        // một kho: tồn theo kho × giá vốn bình quân của pháp nhân; xuất của phiếu ghi kho đó (không ghi kho = kho mặc định của pháp nhân)
        var defaults = (await _db.Warehouses.AsNoTracking().Where(w => w.IsDefault).Select(w => new { w.CompanyId, w.Id }).ToListAsync()).ToDictionary(w => w.CompanyId, w => w.Id);
        Dictionary<(int Item, int Warehouse), decimal>? whQty = null; string? whName = null; var whCompany = 0;
        if (f.WarehouseId is int wid && await _db.Warehouses.AsNoTracking().Where(w => w.Id == wid).Select(w => new { w.Name, w.CompanyId }).FirstOrDefaultAsync() is { } wh)
        { whQty = await WarehouseStock.LoadAsync(_db, itemIds); whName = wh.Name; whCompany = wh.CompanyId; }
        bool InWh(int company, int? w) => whQty == null || (w ?? defaults.GetValueOrDefault(company)) == f.WarehouseId;
        var moves = await _db.StockMovements.AsNoTracking()
            .Where(m => itemIds.Contains(m.ItemId) && m.Date < f.ToExclusive && (m.Type == StockMovementType.Issue || f.IncludeOutflows && m.Type == StockMovementType.Adjust && m.Quantity < 0))
            .Select(m => new { m.Id, m.ItemId, m.CompanyId, m.WarehouseId, m.Date, m.Quantity }).ToListAsync();
        var outs = moves.Where(m => InWh(m.CompanyId, m.WarehouseId)).Select(m => (m.ItemId, m.Date, Qty: Math.Abs(m.Quantity), Value: val.MovementCost.GetValueOrDefault(m.Id))).ToList();
        if (f.IncludeOutflows)
        {
            // trả NCC (đã xác nhận) tính như xuất, theo giá vốn bình quân hiện tại của mặt hàng
            var rets = await _db.VendorReturnLines.AsNoTracking()
                .Where(l => l.VendorReturn!.Status == ReturnStatus.Confirmed && l.PurchaseOrderLine!.ItemId != null && itemIds.Contains(l.PurchaseOrderLine.ItemId.Value))
                .Select(l => new { Item = l.PurchaseOrderLine!.ItemId!.Value, l.VendorReturn!.CompanyId, Wh = l.VendorReturn.WarehouseId ?? (l.VendorReturn.GoodsReceipt != null ? l.VendorReturn.GoodsReceipt.WarehouseId : null),
                    At = l.VendorReturn.ConfirmedAt ?? l.VendorReturn.ReturnDate, l.Quantity, l.UnitPrice }).ToListAsync();
            outs.AddRange(rets.Where(x => x.At < f.ToExclusive && InWh(x.CompanyId, x.Wh))
                .Select(x => (x.Item, x.At, x.Quantity, Math.Round(x.Quantity * (val.Items.TryGetValue((x.CompanyId, x.Item), out var v) ? v.AvgCost : x.UnitPrice), 0))));
        }
        var rows = items.Keys.Select(id =>
        {
            var mine = outs.Where(m => m.ItemId == id).ToList();
            var inPeriod = mine.Where(m => m.Date >= f.From).ToList();
            decimal qty, value;
            if (whQty != null) { qty = whQty.GetValueOrDefault((id, f.WarehouseId!.Value)); value = val.Items.TryGetValue((whCompany, id), out var v) ? Math.Round(qty * v.AvgCost, 0) : 0; }
            else { var stock = val.Items.Where(k => k.Key.Item == id).Select(k => k.Value).ToList(); qty = stock.Sum(s => s.Qty); value = stock.Sum(s => s.Value); }
            return new InventoryHealth.Usage(id, inPeriod.Sum(m => m.Value), value, qty, mine.Count == 0 ? null : mine.Max(m => m.Date), inPeriod.Sum(m => m.Qty));
        }).Where(x => whQty == null || x.StockQty != 0 || x.UsageQty != 0).ToList();
        var abc = InventoryHealth.Abc(rows);
        var trackedDays = pols.GroupBy(p => p.ItemId).ToDictionary(g => g.Key, g => (f.To.Date - g.Min(p => p.TrackFrom).Date).Days);
        var days = Math.Max(1, (f.To.Date - f.From.Date).Days + 1);
        var totalStock = rows.Sum(x => x.StockValue); var totalUsage = rows.Sum(x => x.UsageValue);
        var slow = rows.Where(x => x.StockValue > 0).Select(x => (Row: x, Idle: InventoryHealth.IdleDays(x.LastIssue, f.To))).Select(x => (x.Row, x.Idle, Bucket: InventoryHealth.Bucket(x.Idle, trackedDays.GetValueOrDefault(x.Row.ItemId)))).ToList();
        var dead = slow.Where(x => x.Bucket is "Trên 365 ngày" or "Chưa từng xuất").ToList();
        var stale = slow.Where(x => x.Idle is > 90 || x.Bucket == "Chưa từng xuất").ToList();

        if (whName != null) r.Kpis.Add(new("Kho", whName));
        r.Kpis.Add(new("Giá trị tồn kho hiện tại", totalStock.ToMoney() + " đ", f.IncludeOutflows ? "Tiêu hao gồm cả kiểm kê thiếu và trả nhà cung cấp" : null));
        r.Kpis.Add(new("Tồn quá 90 ngày không xuất", stale.Sum(x => x.Row.StockValue).ToMoney() + " đ", Pc(Pct(stale.Sum(x => x.Row.StockValue), totalStock)) + I18n.T(" giá trị tồn"), stale.Count > 0));
        r.Kpis.Add(new("Tồn chết (trên 365 ngày / chưa từng xuất)", dead.Sum(x => x.Row.StockValue).ToMoney() + " đ", dead.Count + I18n.T(" mặt hàng"), dead.Count > 0));
        r.Kpis.Add(new("Vòng quay tồn kho (năm)", totalStock == 0 ? "–" : Math.Round(totalUsage / totalStock * 365m / days, 1).ToString("0.#"), "giá trị tiêu hao năm hóa / giá trị tồn"));

        r.Tables.Add(new ReportTable
        {
            Title = "Phân loại ABC theo giá trị tiêu hao", Width = 6, Chart = ChartKind.Bar, ChartLabel = 0, ChartValue = 2,
            Note = "A: các mặt hàng chiếm 80% giá trị tiêu hao trong kỳ, B: 15% tiếp theo, C: còn lại. Hàng nhóm A nên kiểm kê và theo dõi điểm đặt hàng chặt hơn.",
            Columns = { new("Nhóm"), new("Số mặt hàng", ColumnKind.Number), new("Giá trị tiêu hao", ColumnKind.Money), new("Tỷ trọng tiêu hao", ColumnKind.Percent), new("Giá trị tồn", ColumnKind.Money) },
            Rows = new[] { 'A', 'B', 'C' }.Select(c => { var g = rows.Where(x => abc[x.ItemId] == c).ToList(); return new object?[] { c.ToString(), g.Count, g.Sum(x => x.UsageValue), Pct(g.Sum(x => x.UsageValue), totalUsage), g.Sum(x => x.StockValue) }; }).ToList(),
            Totals = new object?[] { "Tổng", rows.Count, totalUsage, 100m, totalStock }
        });
        var order = new[] { "Trong 90 ngày", "91–180 ngày", "181–365 ngày", "Trên 365 ngày", "Chưa từng xuất", "Mới theo dõi" };
        r.Tables.Add(new ReportTable
        {
            Title = "Tồn kho theo thời gian không xuất", Width = 6, Chart = ChartKind.Bar, ChartLabel = 0, ChartValue = 2,
            Columns = { new("Thời gian không xuất"), new("Số mặt hàng", ColumnKind.Number), new("Giá trị tồn", ColumnKind.Money), new("Tỷ trọng", ColumnKind.Percent) },
            Rows = order.Select(b => { var g = slow.Where(x => x.Bucket == b).ToList(); return new object?[] { b, g.Count, g.Sum(x => x.Row.StockValue), Pct(g.Sum(x => x.Row.StockValue), totalStock) }; }).Where(x => (int)x[1]! > 0).ToList()
        });
        r.Tables.Add(new ReportTable
        {
            Title = "Hàng chậm luân chuyển (trên 90 ngày không xuất hoặc chưa từng xuất)",
            Note = "Cân nhắc dừng mua, chuyển sang kho đang dùng, trả nhà cung cấp hoặc thanh lý. «Đủ dùng» tính theo mức tiêu hao bình quân trong kỳ.",
            Columns = { new("Mã"), new("Mặt hàng"), new("Nhóm hàng"), new("ABC"), new("Số lượng", ColumnKind.Number), new("ĐVT"), new("Giá trị tồn", ColumnKind.Money), new("Xuất gần nhất", ColumnKind.Date), new("Số ngày không xuất", ColumnKind.Number), new("Đủ dùng (ngày)", ColumnKind.Number) },
            Rows = stale.OrderByDescending(x => x.Row.StockValue).Take(200).Select(x =>
            {
                var it = items[x.Row.ItemId]; var perDay = x.Row.UsageQty / days;
                return new object?[] { it.Code, it.Name, it.Cat, abc[x.Row.ItemId].ToString(), x.Row.StockQty, it.Unit, x.Row.StockValue, x.Row.LastIssue, x.Idle, perDay > 0 ? Math.Round(x.Row.StockQty / perDay, 0) : null };
            }).ToList()
        });
        r.Tables.Add(new ReportTable
        {
            Title = "Mặt hàng nhóm A",
            Columns = { new("Mã"), new("Mặt hàng"), new("Nhóm hàng"), new("Giá trị tiêu hao", ColumnKind.Money), new("Giá trị tồn", ColumnKind.Money), new("Đủ dùng (ngày)", ColumnKind.Number) },
            Rows = rows.Where(x => abc[x.ItemId] == 'A').OrderByDescending(x => x.UsageValue).Select(x =>
            {
                var it = items[x.ItemId]; var perDay = x.UsageQty / days;
                return new object?[] { it.Code, it.Name, it.Cat, x.UsageValue, x.StockValue, perDay > 0 ? Math.Round(x.StockQty / perDay, 0) : null };
            }).ToList()
        });
        return r;
    }
}
