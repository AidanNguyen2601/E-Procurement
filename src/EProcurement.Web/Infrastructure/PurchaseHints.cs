using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Lịch sử giá mua của một mặt hàng theo đơn vị tính gốc trong 12 tháng (PO đã duyệt trở lên, không tính PO đã hủy)</summary>
public record PriceHistory(decimal? LastPrice, DateTime? LastDate, string? LastVendor, string? LastPo, decimal? Avg12, decimal? Min12, decimal? Max12, int Count12, IReadOnlyList<string> Vendors)
{
    public static readonly PriceHistory Empty = new(null, null, null, null, null, null, null, 0, Array.Empty<string>());
}

/// <summary>Chứng từ đang mở; số lượng theo đơn vị gốc (Unit = null) hoặc theo đơn vị không quy đổi được</summary>
public record OpenDoc(int Id, string Number, decimal Quantity, string? Unit = null);

/// <summary>Những gì người đề nghị / người mua nên biết trước khi mua thêm một mặt hàng</summary>
public class ItemHint
{
    public int ItemId { get; init; }
    /// <summary>Đơn vị tính gốc của mặt hàng</summary>
    public string? Unit { get; init; }
    public IReadOnlyDictionary<string, decimal> Conversions { get; init; } = new Dictionary<string, decimal>();
    public PriceHistory Price { get; init; } = PriceHistory.Empty;
    /// <summary>Dòng PO cũ khác đơn vị mà không quy đổi được (không tính vào giá)</summary>
    public int SkippedPriceRows { get; init; }
    public List<OpenDoc> OpenRequests { get; init; } = new();
    public List<OpenDoc> OpenOrders { get; init; } = new();
    /// <summary>Tồn kho theo đơn vị gốc (null = mặt hàng không theo dõi tồn)</summary>
    public decimal? OnHand { get; init; }
    public (int Id, string Number, decimal Price)? Framework { get; init; }

    private string Qty(IEnumerable<OpenDoc> docs) => string.Join(" + ", docs.GroupBy(d => d.Unit).Select(g => g.Sum(x => x.Quantity).ToQty() + " " + (g.Key ?? Unit)));

    /// <summary>Cảnh báo về nhu cầu theo các kiểm tra đang bật</summary>
    /// <param name="detailed">Người xem được đơn hàng / giá: kèm số chứng từ và đơn giá hợp đồng; người khác chỉ thấy số lượng</param>
    public List<string> NeedWarnings(bool detailed = true, PurchaseCheckSettings? s = null)
    {
        s ??= new PurchaseCheckSettings();
        var w = new List<string>();
        if (s.CheckOpenRequests && OpenRequests.Count > 0)
            w.Add(detailed ? I18n.T("Đang có {0} đề nghị khác cho mặt hàng này chưa mua xong: {1}.", OpenRequests.Select(r => r.Id).Distinct().Count(), string.Join(", ", OpenRequests.GroupBy(r => r.Number).Select(g => g.Key + " (" + Qty(g) + ")")))
                : I18n.T("Đang có {0} đề nghị khác cho mặt hàng này chưa mua xong (tổng {1}).", OpenRequests.Select(r => r.Id).Distinct().Count(), Qty(OpenRequests)));
        if (s.CheckOpenOrders && OpenOrders.Count > 0)
            w.Add(detailed ? I18n.T("Đơn hàng còn chờ giao {0}: {1}.", Qty(OpenOrders), string.Join(", ", OpenOrders.Select(o => o.Number).Distinct()))
                : I18n.T("Đơn hàng còn chờ giao {0}.", Qty(OpenOrders)));
        if (s.CheckStock && OnHand is > 0) w.Add(I18n.T("Kho đang còn {0} {1}.", OnHand.Value.ToQty(), Unit));
        if (s.CheckFramework && Framework is { } f) w.Add(detailed ? I18n.T("Có hợp đồng khung {0} (đơn giá {1} đ): đặt theo hợp đồng ở Mua theo hợp đồng khung thay vì mua mới.", f.Number, f.Price.ToMoney())
            : I18n.T("Có hợp đồng khung cho mặt hàng này: đặt theo hợp đồng ở Mua theo hợp đồng khung thay vì mua mới."));
        return w;
    }

    /// <summary>Hệ số quy đổi từ <paramref name="unit"/> về đơn vị gốc (null = không quy đổi được)</summary>
    public decimal? FactorOf(string? unit) => UnitConversion.Factor(unit, Unit, Conversions);

    /// <summary>Tóm tắt giá mua trước đây, quy về đơn vị của dòng đang lập</summary>
    public string? PriceSummary(string? unit = null)
    {
        if (Price.LastPrice is not decimal last) return SkippedPriceRows > 0 ? I18n.T("Có {0} lần mua khác đơn vị chưa khai báo quy đổi – không so được giá.", SkippedPriceRows) : null;
        if (FactorOf(unit) is not decimal f) return I18n.T("Chưa có quy đổi từ {0} sang {1} – không so được giá với các lần mua trước.", unit, Unit);
        var u = string.IsNullOrWhiteSpace(unit) ? Unit : unit.Trim();
        return I18n.T("Lần mua gần nhất {0} đ/{1} ({2}, {3}, {4})", (last * f).ToMoney(), u, Price.LastDate!.Value.ToString("dd/MM/yyyy"), Price.LastVendor, Price.LastPo)
            + (Price.Count12 > 1 ? I18n.T("; 12 tháng: trung bình {0} đ, thấp nhất {1} đ, cao nhất {2} đ, {3} NCC", (Price.Avg12!.Value * f).ToMoney(), (Price.Min12!.Value * f).ToMoney(), (Price.Max12!.Value * f).ToMoney(), Price.Vendors.Count) : "")
            + (SkippedPriceRows > 0 ? I18n.T(" (bỏ qua {0} lần mua khác đơn vị chưa có quy đổi)", SkippedPriceRows) : "") + ".";
    }

    /// <summary>Đơn giá (theo đơn vị của dòng) cao hơn lần mua gần nhất quá ngưỡng → câu cảnh báo</summary>
    public string? PriceAlert(decimal price, string? unit, decimal thresholdPercent) =>
        FactorOf(unit) is decimal f && f > 0 ? PurchaseHints.PriceAlert(price / f, Price, thresholdPercent, f, string.IsNullOrWhiteSpace(unit) ? Unit : unit.Trim()) : null;
}

public static class PurchaseHints
{
    public static readonly PrStatus[] OpenPr = { PrStatus.Submitted, PrStatus.PendingDirector, PrStatus.InApproval, PrStatus.Approved, PrStatus.Processing };
    public static readonly PoStatus[] OpenPo = { PoStatus.PendingApproval, PoStatus.Approved, PoStatus.Issued, PoStatus.PartiallyReceived };

    /// <summary>Đơn giá theo đơn vị gốc cao hơn lần mua gần nhất quá ngưỡng (%) → câu cảnh báo; null = không cảnh báo</summary>
    /// <param name="factor">Hệ số để hiển thị lại theo đơn vị của dòng</param>
    public static string? PriceAlert(decimal basePrice, PriceHistory h, decimal thresholdPercent, decimal factor = 1, string? unit = null)
    {
        if (basePrice <= 0 || h.LastPrice is not decimal last || last <= 0) return null;
        var pct = Math.Round((basePrice - last) / last * 100m, 1);
        if (pct <= thresholdPercent) return null;
        return I18n.T("Đơn giá {0} đ cao hơn lần mua gần nhất {1} đ ({2}) {3}%.", Math.Round(basePrice * factor, 0).ToMoney() + (unit == null ? "" : "/" + unit),
            Math.Round(last * factor, 0).ToMoney() + (unit == null ? "" : "/" + unit), h.LastPo, pct.ToString("0.#"));
    }

    /// <summary>Thống kê giá từ các dòng PO đã quy về đơn vị gốc (thuần để kiểm thử): dòng mới nhất theo ngày đặt, trung bình có trọng số số lượng</summary>
    public static PriceHistory History(IEnumerable<(DateTime Date, decimal Price, decimal Qty, string Vendor, string Po)> rows, DateTime today)
    {
        var all = rows.Where(r => r.Price > 0).OrderByDescending(r => r.Date).ThenByDescending(r => r.Po).ToList();
        if (all.Count == 0) return PriceHistory.Empty;
        var last = all[0];
        var y = all.Where(r => r.Date >= today.AddMonths(-12)).ToList();
        var qty = y.Sum(r => r.Qty);
        decimal? avg = y.Count == 0 ? null : Math.Round(qty > 0 ? y.Sum(r => r.Price * r.Qty) / qty : y.Average(r => r.Price), 2);
        return new(last.Price, last.Date, last.Vendor, last.Po, avg, y.Count == 0 ? null : y.Min(r => r.Price), y.Count == 0 ? null : y.Max(r => r.Price), y.Count,
            y.Select(r => r.Vendor).Distinct().ToList());
    }

    /// <param name="excludePrId">Đề nghị đang xem (không tự báo trùng với chính nó)</param>
    /// <param name="excludePoId">Đơn hàng đang xem (không tính vào lịch sử giá và PO chờ giao)</param>
    /// <param name="convertUnits">Quy đổi theo bảng của mặt hàng; tắt thì chỉ so các dòng cùng đơn vị gốc</param>
    public static async Task<Dictionary<int, ItemHint>> ForItemsAsync(EProcDbContext db, IReadOnlyCollection<int> itemIds, int? excludePrId = null, int? excludePoId = null, bool convertUnits = true)
    {
        var ids = itemIds.Distinct().ToList();
        if (ids.Count == 0) return new();
        var today = DateTime.Today;
        var items = await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).Select(i => new { i.Id, i.Unit, i.UnitConversions }).ToDictionaryAsync(i => i.Id);
        var maps = items.ToDictionary(i => i.Key, i => convertUnits ? UnitConversion.Parse(i.Value.UnitConversions).Map : new Dictionary<string, decimal>());
        decimal? F(int item, string? unit) => items.TryGetValue(item, out var it) ? UnitConversion.Factor(unit, it.Unit, maps[item]) : null;
        var since = today.AddYears(-3);
        var poRows = await db.PurchaseOrderLines.AsNoTracking()
            .Where(l => l.ItemId != null && ids.Contains(l.ItemId.Value) && l.PurchaseOrderId != excludePoId && l.PurchaseOrder!.Status >= PoStatus.Approved && l.PurchaseOrder.Status != PoStatus.Cancelled && l.PurchaseOrder.OrderDate >= since)
            .Select(l => new { Item = l.ItemId!.Value, l.PurchaseOrder!.OrderDate, l.UnitPrice, l.Quantity, l.Unit, Vendor = l.PurchaseOrder.Vendor!.Name, l.PurchaseOrder.Number }).ToListAsync();
        var openPos = await db.PurchaseOrderLines.AsNoTracking()
            .Where(l => l.ItemId != null && ids.Contains(l.ItemId.Value) && l.PurchaseOrderId != excludePoId && OpenPo.Contains(l.PurchaseOrder!.Status) && l.Quantity > l.ReceivedQuantity)
            .Select(l => new { Item = l.ItemId!.Value, l.PurchaseOrderId, l.PurchaseOrder!.Number, Left = l.Quantity - l.ReceivedQuantity, l.Unit }).ToListAsync();
        var openPrs = await db.PurchaseRequestLines.AsNoTracking()
            .Where(l => l.ItemId != null && ids.Contains(l.ItemId.Value) && l.PurchaseRequestId != excludePrId && OpenPr.Contains(l.PurchaseRequest!.Status))
            .Select(l => new { Item = l.ItemId!.Value, l.PurchaseRequestId, l.PurchaseRequest!.Number, l.Quantity, l.Unit }).ToListAsync();
        var tracked = await db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive && ids.Contains(p.ItemId)).Select(p => p.ItemId).Distinct().ToListAsync();
        var stock = tracked.Count == 0 ? new() : await WarehouseStock.LoadAsync(db, tracked);
        var frames = await db.ContractLines.AsNoTracking()
            .Where(l => l.ItemId != null && ids.Contains(l.ItemId.Value) && l.Contract!.IsFramework && l.Contract.Status == ContractStatus.Active && l.Contract.EndDate >= today)
            .Select(l => new { Item = l.ItemId!.Value, l.ContractId, l.Contract!.Number, l.UnitPrice, l.Unit }).ToListAsync();
        // số lượng quy về đơn vị gốc; không quy đổi được thì giữ nguyên đơn vị
        OpenDoc Doc(int item, int id, string no, decimal q, string? unit) => F(item, unit) is decimal f ? new OpenDoc(id, no, q * f) : new OpenDoc(id, no, q, unit?.Trim());
        return ids.ToDictionary(id => id, id =>
        {
            var priced = poRows.Where(r => r.Item == id).Select(r => (Row: r, F: F(id, r.Unit))).ToList();
            return new ItemHint
            {
                ItemId = id, Unit = items.GetValueOrDefault(id)?.Unit, Conversions = maps.GetValueOrDefault(id) ?? new Dictionary<string, decimal>(),
                Price = History(priced.Where(x => x.F != null).Select(x => (x.Row.OrderDate, x.Row.UnitPrice / x.F!.Value, x.Row.Quantity * x.F.Value, x.Row.Vendor, x.Row.Number)), today),
                SkippedPriceRows = priced.Count(x => x.F == null),
                OpenRequests = openPrs.Where(r => r.Item == id).Select(r => Doc(id, r.PurchaseRequestId, r.Number, r.Quantity, r.Unit)).ToList(),
                OpenOrders = openPos.Where(r => r.Item == id).Select(r => Doc(id, r.PurchaseOrderId, r.Number, r.Left, r.Unit)).ToList(),
                OnHand = tracked.Contains(id) ? stock.Where(k => k.Key.Item == id).Sum(k => k.Value) : null,
                Framework = frames.Where(f => f.Item == id).Select(f => (f.ContractId, f.Number, Price: F(id, f.Unit) is decimal k ? f.UnitPrice / k : (decimal?)null))
                    .Where(f => f.Price != null).OrderBy(f => f.Price).Select(f => ((int, string, decimal)?)(f.ContractId, f.Number, Math.Round(f.Price!.Value, 0))).FirstOrDefault()
                    ?? frames.Where(f => f.Item == id).Select(f => ((int, string, decimal)?)(f.ContractId, f.Number, f.UnitPrice)).FirstOrDefault()
            };
        });
    }

    /// <summary>Cảnh báo nhu cầu của một đề nghị theo thiết lập (dùng khi gửi duyệt)</summary>
    public static async Task<List<string>> PrWarningsAsync(EProcDbContext db, PurchaseRequest pr, PurchaseCheckSettings s)
    {
        if (pr.ContractId != null) return new();
        var lines = pr.Lines.Where(l => l.ItemId != null).ToList();
        var hints = await ForItemsAsync(db, lines.Select(l => l.ItemId!.Value).ToList(), excludePrId: pr.Id, convertUnits: s.ConvertUnits);
        return lines.SelectMany(l => hints.TryGetValue(l.ItemId!.Value, out var h) ? h.NeedWarnings(true, s).Select(w => l.Description + ": " + w) : Enumerable.Empty<string>()).Distinct().ToList();
    }

    /// <summary>Cảnh báo giá của một đơn hàng theo thiết lập (dùng khi trình duyệt)</summary>
    public static async Task<List<string>> PoPriceWarningsAsync(EProcDbContext db, PurchaseOrder po, PurchaseCheckSettings s)
    {
        var lines = po.Lines.Where(l => l.ItemId != null).ToList();
        var hints = await ForItemsAsync(db, lines.Select(l => l.ItemId!.Value).ToList(), excludePoId: po.Id, convertUnits: s.ConvertUnits);
        return lines.Select(l => hints.TryGetValue(l.ItemId!.Value, out var h) ? h.PriceAlert(l.UnitPrice, l.Unit, s.PriceAlertPercent) is string a ? l.Description + ": " + a : null : null)
            .Where(x => x != null).Select(x => x!).ToList();
    }
}
