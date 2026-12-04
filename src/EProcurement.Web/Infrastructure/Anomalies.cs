using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

public enum AnomalySeverity
{
    [System.ComponentModel.DataAnnotations.Display(Name = "Lưu ý")] Info = 1,
    [System.ComponentModel.DataAnnotations.Display(Name = "Cảnh báo")] Warning = 2,
    [System.ComponentModel.DataAnnotations.Display(Name = "Nghiêm trọng")] High = 3
}

public record Anomaly(string Rule, AnomalySeverity Severity, string Title, string Detail, string? Url, DateTime? At = null, decimal? Amount = null)
{
    /// <summary>Khóa ổn định theo loại + nội dung: dùng để ghi nhận đã rà soát và chống báo lặp</summary>
    public string Key => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Rule + "|" + Title + "|" + Url)))[..32].ToLowerInvariant();
}

/// <summary>Dữ liệu đầu vào cho bộ phát hiện bất thường (tách khỏi CSDL để test được)</summary>
public class AnomalyData
{
    public record Po(int Id, string Number, int? VendorId, int? CreatorId, decimal Total, DateTime At);
    public record Vd(int Id, string Code, string Name, string? Phone, string? Email, string? Address, string? BankAccount, DateTime CreatedAt);
    /// <summary>Một hồ sơ chào giá / dự thầu trong một đợt lựa chọn NCC</summary>
    public record Bid(string Kind, int EventId, string EventNumber, int VendorId, decimal Price);
    public List<Po> Pos { get; set; } = new();
    public List<Vd> Vendors { get; set; } = new();
    public List<Bid> Bids { get; set; } = new();
    public Dictionary<int, string> Users { get; set; } = new();
    public decimal PoThreshold { get; set; } = 100_000_000;
}

public static class AnomalyRules
{
    public const string SplitPo = "split-po", NearThreshold = "near-threshold", SharedIdentity = "shared-identity", IdenticalBids = "identical-bids",
        TightBids = "tight-bids", Concentration = "concentration", NewVendorBigOrder = "new-vendor-big-order";

    public static readonly Dictionary<string, string> Labels = new()
    {
        [SplitPo] = "Chia nhỏ đơn hàng dưới ngưỡng duyệt",
        [NearThreshold] = "Đơn hàng dồn sát dưới ngưỡng duyệt",
        [SharedIdentity] = "NCC dùng chung thông tin định danh",
        [IdenticalBids] = "Giá chào / dự thầu giống hệt nhau",
        [TightBids] = "Giá chào / dự thầu sát nhau bất thường",
        [Concentration] = "Người mua tập trung vào một NCC",
        [NewVendorBigOrder] = "NCC mới tạo đã nhận đơn lớn",
    };

    /// <summary>Bỏ dấu tiếng Việt, chỉ giữ chữ và số, viết thường – để "Nguyễn Huệ" và "nguyen hue" được coi là một</summary>
    private static string Norm(string? s)
    {
        var d = (s ?? "").Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var ch in d)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            var c = ch is 'đ' or 'Đ' ? 'd' : ch;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    public static List<Anomaly> Detect(AnomalyData d)
    {
        var res = new List<Anomaly>();
        string User(int? id) => id.HasValue && d.Users.TryGetValue(id.Value, out var n) ? n : "?";
        string Vendor(int? id) => d.Vendors.FirstOrDefault(v => v.Id == id)?.Name ?? "?";
        var t = d.PoThreshold;
        var pos = d.Pos.Where(p => p.VendorId.HasValue).OrderBy(p => p.At).ToList();

        // 1. Chia nhỏ: cùng người lập + cùng NCC, các PO < ngưỡng trong 7 ngày nhưng tổng ≥ ngưỡng
        if (t > 0)
            foreach (var g in pos.Where(p => p.Total < t && p.CreatorId.HasValue).GroupBy(p => (p.CreatorId, p.VendorId)))
            {
                var list = g.OrderBy(p => p.At).ToList();
                for (var i = 0; i < list.Count; i++)
                {
                    var win = list.Where(p => p.At >= list[i].At && p.At <= list[i].At.AddDays(7)).ToList();
                    if (win.Count >= 2 && win.Sum(p => p.Total) >= t)
                    {
                        res.Add(new Anomaly(SplitPo, AnomalySeverity.High, $"{User(g.Key.CreatorId)} → {Vendor(g.Key.VendorId)}: {win.Count} PO trong 7 ngày",
                            $"Từng PO < {t:N0} nhưng tổng {win.Sum(p => p.Total):N0}: {string.Join(", ", win.Select(p => p.Number))}. Có dấu hiệu chia nhỏ để tránh Giám đốc duyệt.",
                            $"/PurchaseOrders/Details/{win[0].Id}", win[0].At, win.Sum(p => p.Total)));
                        i += win.Count - 1; // không báo trùng cùng cụm
                    }
                }
            }

        // 2. Dồn sát dưới ngưỡng: ≥ 3 PO trong [90%, 100%) ngưỡng của cùng một người lập
        if (t > 0)
            foreach (var g in pos.Where(p => p.Total >= t * 0.9m && p.Total < t && p.CreatorId.HasValue).GroupBy(p => p.CreatorId))
                if (g.Count() >= 3)
                    res.Add(new Anomaly(NearThreshold, AnomalySeverity.Warning, $"{User(g.Key)}: {g.Count()} PO ở mức 90–100% ngưỡng duyệt",
                        $"Các PO: {string.Join(", ", g.Select(p => p.Number))}. Giá trị dồn sát dưới {t:N0} bất thường.", $"/PurchaseOrders/Details/{g.First().Id}", g.Max(p => p.At), g.Sum(p => p.Total)));

        // 3. Thông tin định danh trùng giữa các NCC
        void Shared(string label, Func<AnomalyData.Vd, string> key, AnomalySeverity sev)
        {
            foreach (var g in d.Vendors.Select(v => (V: v, K: key(v))).Where(x => x.K.Length >= 6).GroupBy(x => x.K).Where(g => g.Count() >= 2))
                res.Add(new Anomaly(SharedIdentity, sev, $"{label} trùng giữa {g.Count()} NCC",
                    string.Join("; ", g.Select(x => x.V.Code + " – " + x.V.Name)) + $" (giá trị: {g.First().K}). NCC có thể cùng một chủ hoặc thông thầu.", $"/Vendors/Details/{g.First().V.Id}"));
        }
        Shared("Số tài khoản ngân hàng", v => Norm(v.BankAccount), AnomalySeverity.High);
        Shared("Số điện thoại", v => Norm(v.Phone), AnomalySeverity.High);
        Shared("Email", v => (v.Email ?? "").Trim().ToLowerInvariant(), AnomalySeverity.High);
        Shared("Địa chỉ", v => Norm(v.Address), AnomalySeverity.Warning);

        // 4. Giá chào giống hệt hoặc sát nhau trong cùng một đợt
        foreach (var ev in d.Bids.Where(b => b.Price > 0).GroupBy(b => (b.Kind, b.EventId)))
        {
            var bids = ev.ToList();
            if (bids.Count < 2) continue;
            var url = ev.Key.Kind == "Tender" ? $"/Tenders/Details/{ev.Key.EventId}" : $"/Rfqs/Details/{ev.Key.EventId}";
            var dup = bids.GroupBy(b => b.Price).FirstOrDefault(g => g.Select(b => b.VendorId).Distinct().Count() >= 2);
            if (dup != null)
                res.Add(new Anomaly(IdenticalBids, AnomalySeverity.High, $"{bids[0].EventNumber}: {dup.Count()} NCC chào cùng giá {dup.Key:N0}",
                    string.Join(", ", dup.Select(b => Vendor(b.VendorId))) + ". Giá giống hệt gợi ý thông thầu.", url, null, dup.Key));
            else if (bids.Count >= 3 && (bids.Max(b => b.Price) - bids.Min(b => b.Price)) / bids.Min(b => b.Price) < 0.005m)
                res.Add(new Anomaly(TightBids, AnomalySeverity.Warning, $"{bids[0].EventNumber}: {bids.Count} giá chào chênh nhau dưới 0,5%",
                    $"Từ {bids.Min(b => b.Price):N0} đến {bids.Max(b => b.Price):N0}. Mặt bằng giá thường phân tán hơn – nên rà soát độc lập.", url));
        }

        // 5. Tập trung: một người mua dồn ≥ 70% PO (từ 6 PO) vào một NCC
        foreach (var g in pos.Where(p => p.CreatorId.HasValue).GroupBy(p => p.CreatorId))
        {
            var n = g.Count(); if (n < 6) continue;
            var top = g.GroupBy(p => p.VendorId).OrderByDescending(x => x.Count()).First();
            if ((decimal)top.Count() / n >= 0.7m && d.Pos.Select(p => p.VendorId).Distinct().Count() >= 3)
                res.Add(new Anomaly(Concentration, AnomalySeverity.Warning, $"{User(g.Key)}: {top.Count()}/{n} PO cho {Vendor(top.Key)}",
                    $"Chiếm {top.Count() * 100 / n}% số đơn của người này (tổng {top.Sum(p => p.Total):N0}). Cần xem việc chọn NCC có cạnh tranh không.", $"/Vendors/Details/{top.Key}", null, top.Sum(p => p.Total)));
        }

        // 6. NCC mới tạo (≤ 30 ngày) nhận đơn ≥ ngưỡng
        foreach (var p in pos.Where(p => t > 0 && p.Total >= t))
        {
            var v = d.Vendors.FirstOrDefault(x => x.Id == p.VendorId);
            if (v != null && p.At - v.CreatedAt <= TimeSpan.FromDays(30) && p.At >= v.CreatedAt)
                res.Add(new Anomaly(NewVendorBigOrder, AnomalySeverity.Warning, $"{p.Number}: {v.Name} mới tạo {(p.At - v.CreatedAt).Days} ngày trước",
                    $"PO {p.Total:N0} giao cho NCC vừa đăng ký. Kiểm tra sơ tuyển và thẩm định NCC.", $"/PurchaseOrders/Details/{p.Id}", p.At, p.Total));
        }
        return res.OrderByDescending(a => a.Severity).ThenByDescending(a => a.At ?? DateTime.MinValue).ToList();
    }

    public static async Task<AnomalyData> LoadAsync(EProcDbContext db, DateTime from, decimal poThreshold)
    {
        var d = new AnomalyData { PoThreshold = poThreshold, Users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.FullName) };
        var pos = await db.PurchaseOrders.AsNoTracking().Where(p => p.CreatedAt >= from && p.Status != PoStatus.Cancelled && p.Status != PoStatus.Draft)
            .Select(p => new { p.Id, p.Number, p.VendorId, p.Total, p.CreatedAt }).ToListAsync();
        var ids = pos.Select(p => p.Id).ToList();
        var creators = (await db.ApprovalHistories.AsNoTracking().Where(h => h.DocumentType == DocType.PO && ids.Contains(h.DocumentId)).OrderBy(h => h.Id)
            .Select(h => new { h.DocumentId, h.UserId }).ToListAsync()).GroupBy(h => h.DocumentId).ToDictionary(g => g.Key, g => g.First().UserId);
        d.Pos = pos.Select(p => new AnomalyData.Po(p.Id, p.Number, p.VendorId, creators.TryGetValue(p.Id, out var c) ? c : null, p.Total, p.CreatedAt)).ToList();
        d.Vendors = await db.Vendors.AsNoTracking().Select(v => new AnomalyData.Vd(v.Id, v.Code, v.Name, v.Phone, v.Email, v.Address, v.BankAccount, v.CreatedAt)).ToListAsync();
        var tb = await db.TenderBidders.AsNoTracking().Where(b => b.Submitted && b.Tender!.CreatedAt >= from)
            .Select(b => new { b.TenderId, b.Tender!.Number, b.VendorId, b.BidPrice, b.DiscountPercent }).ToListAsync();
        d.Bids.AddRange(tb.Select(b => new AnomalyData.Bid("Tender", b.TenderId, b.Number, b.VendorId, Math.Round(b.BidPrice * (1 - b.DiscountPercent / 100m), 0))));
        var rq = await db.RfqVendors.AsNoTracking().Where(r => r.RespondedAt != null && r.Rfq!.IssueDate >= from)
            .Select(r => new { r.RfqId, r.Rfq!.Number, r.VendorId, r.TotalAmount }).ToListAsync();
        d.Bids.AddRange(rq.Select(r => new AnomalyData.Bid("RFQ", r.RfqId, r.Number, r.VendorId, r.TotalAmount)));
        return d;
    }
}
