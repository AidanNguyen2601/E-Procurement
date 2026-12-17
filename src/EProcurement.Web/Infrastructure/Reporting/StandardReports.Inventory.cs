using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure.Reporting;

public partial class StandardReports
{
    /// <summary>
    /// Xuất kho và tiêu hao theo phòng ban trong kỳ, tính tiền theo giá vốn bình quân gia quyền; kèm giá trị tồn hiện tại theo nhóm hàng.
    /// Lọc theo phòng ban (gồm đơn vị cấp dưới) và nhóm hàng.
    /// </summary>
    private async Task<ReportResult> ConsumptionAsync(ReportFilter f)
    {
        var r = New("consumption");
        var val = await StockValuation.LoadAsync(_db);
        var depts = f.Depts;
        var q = _db.StockMovements.AsNoTracking().Where(m => m.Type == StockMovementType.Issue && m.Date >= f.From && m.Date < f.ToExclusive);
        if (depts.Count > 0) q = q.Where(m => m.Department != null && depts.Contains(m.Department));
        if (f.CategoryId.HasValue) q = q.Where(m => m.Item!.CategoryId == f.CategoryId);
        var issues = await q.Select(m => new { m.Id, m.Date, Dept = m.Department, m.ItemId, Code = m.Item!.Code, Name = m.Item.Name, m.Item.Unit, Cat = m.Item.Category!.Name, m.Quantity, m.StockRequestId,
                Wh = m.Warehouse != null ? m.Warehouse.Name : null })
            .ToListAsync();
        decimal Cost(int id) => val.MovementCost.GetValueOrDefault(id);
        const string none = "(không ghi phòng ban)";
        var total = issues.Sum(i => Cost(i.Id));
        r.Kpis.Add(new("Giá trị xuất kho", total.ToMoney() + " đ", "giá vốn bình quân"));
        r.Kpis.Add(new("Lượt xuất", issues.Count.ToString(), $"{issues.Count(i => i.StockRequestId != null)} theo phiếu cấp phát"));
        r.Kpis.Add(new("Phòng ban nhận hàng", issues.Select(i => i.Dept ?? none).Distinct().Count().ToString()));
        r.Kpis.Add(new("Giá trị tồn kho hiện tại", val.TotalValue.ToMoney() + " đ"));

        var byDept = issues.GroupBy(i => i.Dept ?? none).Select(g => new { Dept = g.Key, Value = g.Sum(i => Cost(i.Id)), Count = g.Count(), Items = g.Select(i => i.ItemId).Distinct().Count() })
            .OrderByDescending(x => x.Value).ToList();
        r.Tables.Add(new ReportTable
        {
            Title = "Tiêu hao theo phòng ban", Chart = ChartKind.Bar, ChartLabel = 0, ChartValue = 1, Width = 6,
            Columns = { new("Phòng ban"), new("Giá trị", ColumnKind.Money), new("Lượt xuất", ColumnKind.Number), new("Số mặt hàng", ColumnKind.Number), new("Tỷ trọng", ColumnKind.Percent) },
            Rows = byDept.Select(x => new object?[] { x.Dept, x.Value, x.Count, x.Items, Pct(x.Value, total) }).ToList(),
            Totals = new object?[] { "Tổng", total, issues.Count, issues.Select(i => i.ItemId).Distinct().Count(), 100m }
        });
        var byItem = issues.GroupBy(i => new { i.ItemId, i.Code, i.Name, i.Unit, i.Cat }).Select(g => new { g.Key, Qty = g.Sum(i => i.Quantity), Value = g.Sum(i => Cost(i.Id)), Depts = g.Select(i => i.Dept ?? none).Distinct().Count() })
            .OrderByDescending(x => x.Value).ToList();
        r.Tables.Add(new ReportTable
        {
            Title = "Mặt hàng tiêu hao nhiều nhất", Width = 6,
            Columns = { new("Mã"), new("Mặt hàng"), new("Nhóm hàng"), new("Số lượng", ColumnKind.Number), new("ĐVT"), new("Giá trị", ColumnKind.Money), new("Số phòng ban", ColumnKind.Number) },
            Rows = byItem.Take(50).Select(x => new object?[] { x.Key.Code, x.Key.Name, x.Key.Cat, x.Qty, x.Key.Unit, x.Value, x.Depts }).ToList()
        });
        r.Tables.Add(new ReportTable
        {
            Title = "Chi tiết theo phòng ban × mặt hàng",
            Columns = { new("Phòng ban"), new("Mã"), new("Mặt hàng"), new("Số lượng", ColumnKind.Number), new("ĐVT"), new("Giá trị", ColumnKind.Money), new("Lần xuất gần nhất", ColumnKind.Date) },
            Rows = issues.GroupBy(i => new { Dept = i.Dept ?? none, i.Code, i.Name, i.Unit })
                .Select(g => new object?[] { g.Key.Dept, g.Key.Code, g.Key.Name, g.Sum(i => i.Quantity), g.Key.Unit, g.Sum(i => Cost(i.Id)), g.Max(i => i.Date) })
                .OrderBy(x => (string)x[0]!).ThenByDescending(x => (decimal)x[5]!).ToList()
        });

        // giá trị tồn hiện tại theo nhóm hàng (không phụ thuộc kỳ lọc)
        var itemIds = val.Items.Keys.Select(k => k.Item).Distinct().ToList();
        var items = await _db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).Select(i => new { i.Id, i.CategoryId, Cat = i.Category!.Name }).ToDictionaryAsync(i => i.Id);
        var stock = val.Items.Where(k => items.ContainsKey(k.Key.Item) && (f.CategoryId == null || items[k.Key.Item].CategoryId == f.CategoryId))
            .GroupBy(k => items[k.Key.Item].Cat).Select(g => new { Cat = g.Key, Value = g.Sum(x => x.Value.Value), Items = g.Count(x => x.Value.Qty > 0) }).OrderByDescending(x => x.Value).ToList();
        r.Tables.Add(new ReportTable
        {
            Title = "Giá trị tồn kho hiện tại theo nhóm hàng", Chart = ChartKind.Bar, ChartLabel = 0, ChartValue = 1,
            Note = "Bình quân gia quyền di động theo mặt hàng: nhập theo đơn giá PO trước VAT, tồn đầu kỳ theo đơn giá đầu kỳ (thiếu thì giá tham khảo). Không phụ thuộc kỳ lọc.",
            Columns = { new("Nhóm hàng"), new("Giá trị tồn", ColumnKind.Money), new("Mặt hàng còn tồn", ColumnKind.Number) },
            Rows = stock.Select(x => new object?[] { x.Cat, x.Value, x.Items }).ToList(),
            Totals = new object?[] { "Tổng", stock.Sum(x => x.Value), stock.Sum(x => x.Items) }
        });
        return r;
    }
}
