using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Mốc của một đề nghị gắn với đơn hàng (đơn theo gói có thể gom nhiều đề nghị)</summary>
public record PrMark(int Id, string Number, DateTime? Submitted, DateTime? Approved, DateTime Needed, bool Estimated)
{
    public double? Approval => PoCycle.D(Submitted, Approved);
}

/// <summary>Các mốc thời gian của một đơn hàng, từ đề nghị đến nhận đủ hàng</summary>
public record PoCycle(int PoId, string PoNumber, IReadOnlyList<PrMark> Requests, int BuyerId, string Buyer, string Category, int? CategoryId, ProcurementMethod? Method,
    int? VendorId, string Vendor, DateTime? RfqIssued, DateTime PoCreated, DateTime OrderDate, DateTime? Issued, DateTime? VendorConfirmed,
    DateTime? FirstReceipt, DateTime? LastReceipt, bool FullyReceived, DateTime Promised)
{
    internal static double? D(DateTime? a, DateTime? b) => a is DateTime x && b is DateTime y && y >= x ? Math.Round((y - x).TotalDays, 1) : null;
    public string? PrNumber => Requests.Count == 0 ? null : string.Join(", ", Requests.Select(r => r.Number));
    /// <summary>Đề nghị gửi sớm nhất</summary>
    public DateTime? Submitted => Requests.Where(r => r.Submitted != null).Select(r => r.Submitted).Min();
    /// <summary>Đề nghị cuối cùng được duyệt (gói gom nhiều đề nghị: mua sau khi đủ đề nghị)</summary>
    public DateTime? Approved => Requests.Any(r => r.Approved == null) ? null : Requests.Select(r => r.Approved).Max();
    public DateTime? Needed => Requests.Count == 0 ? null : Requests.Min(r => r.Needed);
    public bool UsesEstimate => Requests.Any(r => r.Estimated);
    /// <summary>Gửi duyệt → duyệt xong (đơn gom nhiều đề nghị: đề nghị lâu nhất)</summary>
    public double? Approval => Requests.Select(r => r.Approval).Max();
    /// <summary>Duyệt xong → bắt đầu lựa chọn NCC (phát hành RFQ, hoặc lập PO khi không chào giá)</summary>
    public double? Waiting => D(Approved, RfqIssued ?? PoCreated);
    /// <summary>Phát hành RFQ → lập PO</summary>
    public double? Sourcing => D(RfqIssued, PoCreated);
    /// <summary>Lập PO → gửi NCC</summary>
    public double? PoApproval => D(PoCreated, Issued);
    /// <summary>Gửi NCC → NCC xác nhận đơn</summary>
    public double? VendorConfirmation => D(Issued, VendorConfirmed);
    /// <summary>Gửi NCC → nhận lần đầu</summary>
    public double? FirstDelivery => D(Issued ?? OrderDate, FirstReceipt);
    /// <summary>Chưa nhận đủ mà đã quá ngày giao hẹn (tính đến hôm nay)</summary>
    public bool OverdueOpen => !FullyReceived && Issued != null && Promised.Date < DateTime.Today;
    /// <summary>Gửi NCC (hoặc ngày đặt) → nhận đủ hàng</summary>
    public double? Delivery => FullyReceived ? D(Issued ?? OrderDate, LastReceipt) : null;
    /// <summary>Gửi duyệt đề nghị → nhận đủ hàng</summary>
    public double? Total => FullyReceived ? D(Submitted, LastReceipt) : null;
    public bool? MetNeedDate => FullyReceived && Needed is DateTime n ? LastReceipt!.Value.Date <= n.Date : null;
    /// <summary>Từng đề nghị của đơn có kịp ngày cần hàng không (đơn chưa nhận đủ: null)</summary>
    public IEnumerable<bool> NeedDateByRequest => FullyReceived ? Requests.Select(r => LastReceipt!.Value.Date <= r.Needed.Date) : Enumerable.Empty<bool>();
    public bool? MetPromise => FullyReceived ? LastReceipt!.Value.Date <= Promised.Date : null;
    public double? LateDays => FullyReceived && LastReceipt!.Value.Date > Promised.Date ? (LastReceipt.Value.Date - Promised.Date).TotalDays : null;
}

public record CycleStat(int Count, double? Average, double? Median, double? P90);

/// <summary>Thời gian chu kỳ mua sắm và thời gian giao hàng thực tế (đọc từ mốc của PR, RFQ, PO, phiếu nhận)</summary>
public static class CycleTimes
{
    public static CycleStat Stat(IEnumerable<double?> values)
    {
        var v = values.Where(x => x != null).Select(x => x!.Value).OrderBy(x => x).ToList();
        if (v.Count == 0) return new(0, null, null, null);
        double Q(double p) { var i = (int)Math.Ceiling(p * v.Count) - 1; return v[Math.Clamp(i, 0, v.Count - 1)]; }
        return new(v.Count, Math.Round(v.Average(), 1), Q(0.5), Q(0.9));
    }

    /// <summary>Đơn hàng đặt trong khoảng [from, to] (đã duyệt trở lên, không tính đơn hủy) kèm mốc thời gian</summary>
    public static async Task<List<PoCycle>> LoadAsync(EProcDbContext db, DateTime from, DateTime to, IReadOnlyCollection<int>? vendorIds = null)
    {
        var end = to.Date.AddDays(1);
        var vids = vendorIds?.Distinct().ToList();
        var pos = await db.PurchaseOrders.AsNoTracking().Where(p => p.Status >= PoStatus.Approved && p.Status != PoStatus.Cancelled && p.OrderDate >= from.Date && p.OrderDate < end)
            .Where(p => vids == null || p.VendorId != null && vids.Contains(p.VendorId.Value))
            .Select(p => new { p.Id, p.Number, p.PurchaseRequestId, p.PackageId, p.RfqId, p.BuyerId, Buyer = p.Buyer!.FullName, p.Method, p.VendorId, Vendor = p.Vendor != null ? p.Vendor.Name : "—",
                p.CreatedAt, p.OrderDate, p.IssuedAt, p.VendorConfirmedAt, p.DeliveryDate, Full = p.Status == PoStatus.Received || p.ClosedShortAt != null }).ToListAsync();
        if (pos.Count == 0) return new();
        var ids = pos.Select(p => p.Id).ToList();
        var prIds = pos.Where(p => p.PurchaseRequestId != null).Select(p => p.PurchaseRequestId!.Value).ToList();
        var pkgIds = pos.Where(p => p.PurchaseRequestId == null && p.PackageId != null).Select(p => p.PackageId!.Value).ToList();
        var prs = await db.PurchaseRequests.AsNoTracking().Where(r => prIds.Contains(r.Id) || r.PackageId != null && pkgIds.Contains(r.PackageId.Value))
            .Select(r => new { r.Id, r.Number, r.PackageId, r.SubmittedAt, r.ApprovedAt, r.ApprovedAtEstimated, r.NeededDate }).ToListAsync();
        var rfqIds = pos.Where(p => p.RfqId != null).Select(p => p.RfqId!.Value).ToList();
        var rfqs = await db.Rfqs.AsNoTracking().Where(r => rfqIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.IssueDate);
        var receipts = (await db.GoodsReceipts.AsNoTracking().Where(g => ids.Contains(g.PurchaseOrderId)).Select(g => new { g.PurchaseOrderId, g.ReceiptDate }).ToListAsync())
            .GroupBy(g => g.PurchaseOrderId).ToDictionary(g => g.Key, g => (First: g.Min(x => x.ReceiptDate), Last: g.Max(x => x.ReceiptDate)));
        var cats = (await db.PurchaseOrderLines.AsNoTracking().Where(l => ids.Contains(l.PurchaseOrderId))
                .Select(l => new { l.PurchaseOrderId, l.Amount, CatId = l.Item != null ? l.Item.CategoryId : null, Cat = l.Item != null && l.Item.Category != null ? l.Item.Category.Name : null }).ToListAsync())
            .GroupBy(l => l.PurchaseOrderId).ToDictionary(g => g.Key, g => g.GroupBy(x => (x.CatId, x.Cat)).OrderByDescending(c => c.Sum(x => x.Amount)).First().Key);
        return pos.Select(p =>
        {
            var mine = p.PurchaseRequestId != null ? prs.Where(r => r.Id == p.PurchaseRequestId) : prs.Where(r => p.PackageId != null && r.PackageId == p.PackageId);
            var marks = mine.OrderBy(r => r.SubmittedAt).Select(r => new PrMark(r.Id, r.Number, r.SubmittedAt, r.ApprovedAt, r.NeededDate, r.ApprovedAtEstimated)).ToList();
            var rc = receipts.TryGetValue(p.Id, out var x) ? x : ((DateTime First, DateTime Last)?)null;
            var cat = cats.GetValueOrDefault(p.Id);
            return new PoCycle(p.Id, p.Number, marks, p.BuyerId, p.Buyer, cat.Cat ?? "(Ngoài danh mục)", cat.CatId, p.Method, p.VendorId, p.Vendor,
                p.RfqId is int rid && rfqs.TryGetValue(rid, out var issue) ? issue : null, p.CreatedAt, p.OrderDate, p.IssuedAt, p.VendorConfirmedAt,
                rc?.First, rc?.Last, p.Full && rc != null, p.DeliveryDate);
        }).ToList();
    }

    /// <summary>Thời gian giao thực tế của từng NCC trong 24 tháng (đơn đã nhận đủ)</summary>
    public static async Task<Dictionary<int, VendorLead>> VendorLeadAsync(EProcDbContext db, IReadOnlyCollection<int> vendorIds)
    {
        // đơn đã nhận đủ, cùng đơn đã quá hạn giao mà chưa nhận đủ (tính là trễ)
        var rows = (await LoadAsync(db, DateTime.Today.AddMonths(-24), DateTime.Today, vendorIds)).Where(c => c.VendorId is int v && vendorIds.Contains(v) && (c.FullyReceived || c.OverdueOpen)).ToList();
        return rows.GroupBy(c => c.VendorId!.Value).ToDictionary(g => g.Key, g => VendorLead.From(g.ToList()));
    }

    /// <summary>Số ngày điển hình từ gửi đề nghị đến nhận đủ hàng theo nhóm hàng (trung vị, cần tối thiểu 3 đơn) trong 24 tháng</summary>
    public static async Task<Dictionary<int, CycleStat>> CategoryCycleAsync(EProcDbContext db)
    {
        var rows = (await LoadAsync(db, DateTime.Today.AddMonths(-24), DateTime.Today)).Where(c => c.CategoryId != null && c.Total != null).ToList();
        return rows.GroupBy(c => c.CategoryId!.Value).Select(g => (g.Key, Stat: Stat(g.Select(c => c.Total)))).Where(x => x.Stat.Count >= 3).ToDictionary(x => x.Key, x => x.Stat);
    }

    /// <summary>Ngày cần hàng sớm hơn thời gian mua điển hình của nhóm hàng → câu cảnh báo</summary>
    public static string? NeedDateWarning(DateTime needed, DateTime today, string category, CycleStat typical)
    {
        if (typical.Median is not double m) return null;
        var left = (needed.Date - today.Date).TotalDays;
        return left < m ? I18n.T("Nhóm hàng {0} thường mất khoảng {1} ngày từ đề nghị đến nhận hàng (trung vị {2} đơn); ngày cần hàng chỉ còn {3} ngày.", category, Math.Round(m).ToString("0"), typical.Count, Math.Max(0, left).ToString("0")) : null;
    }
}

/// <summary>Thời gian giao thực tế của một NCC</summary>
/// <param name="Orders">Đơn đã nhận đủ</param>
/// <param name="OpenOverdue">Đơn quá hạn giao mà chưa nhận đủ (tính vào tỷ lệ trễ)</param>
/// <param name="FirstDeliveryDays">Trung bình từ gửi NCC đến lần nhận đầu tiên</param>
public record VendorLead(int Orders, double? AverageDays, double? LatePercent, double? AverageLateDays, int OpenOverdue = 0, double? FirstDeliveryDays = null)
{
    public static VendorLead From(IReadOnlyList<PoCycle> rows)
    {
        var full = rows.Where(r => r.FullyReceived).ToList();
        var open = rows.Count(r => r.OverdueOpen);
        var d = CycleTimes.Stat(full.Select(r => r.Delivery));
        var late = full.Where(r => r.MetPromise == false).ToList();
        var basis = full.Count + open;
        return new(full.Count, d.Average, basis == 0 ? null : Math.Round((late.Count + open) * 100.0 / basis, 0), late.Count == 0 ? null : Math.Round(late.Average(r => r.LateDays ?? 0), 1),
            open, CycleTimes.Stat(rows.Select(r => r.FirstDelivery)).Average);
    }

    /// <summary>Cam kết giao nhanh hơn hẳn thực tế trước đây (ít hơn trung bình quá max(3 ngày, 30%)) → câu cảnh báo</summary>
    public string? PromiseWarning(int? promisedDays)
    {
        if (promisedDays is not int p || AverageDays is not double avg || Orders < 2) return null;
        return avg - p > Math.Max(3, avg * 0.3) ? I18n.T("Cam kết {0} ngày, trước đây trung bình {1} ngày", p, Math.Round(avg).ToString("0")) : null;
    }
}
