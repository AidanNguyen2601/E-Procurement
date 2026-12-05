using System.Text.Json;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

// ===================================================================== C1. Đấu giá ngược
public record AuctionRank(int VendorId, decimal Amount, DateTime At, int Rank);

/// <summary>Quy tắc thuần của phiên đấu giá ngược (không phụ thuộc cơ sở dữ liệu để kiểm thử được)</summary>
public static class Auctions
{
    /// <summary>Phiên đang mở nhưng quá giờ đóng thì chuyển sang "đã kết thúc" (tính khi đọc, không cần tiến trình nền)</summary>
    public static bool Normalize(Auction a, DateTime now)
    {
        if (a.Status == AuctionStatus.Open && now >= a.EndAt) { a.Status = AuctionStatus.Closed; return true; }
        return false;
    }

    public static bool IsLive(Auction a, DateTime now) => a.Status == AuctionStatus.Open && now >= a.StartAt && now < a.EndAt;

    /// <summary>Xếp hạng: mỗi NCC lấy giá thấp nhất của mình; thấp hơn xếp trên, bằng giá thì ai chào trước xếp trên</summary>
    public static List<AuctionRank> Ranking(IEnumerable<AuctionBid> bids)
    {
        var best = bids.GroupBy(b => b.VendorId).Select(g => g.OrderBy(b => b.Amount).ThenBy(b => b.PlacedAt).First())
            .OrderBy(b => b.Amount).ThenBy(b => b.PlacedAt).ToList();
        return best.Select((b, i) => new AuctionRank(b.VendorId, b.Amount, b.PlacedAt, i + 1)).ToList();
    }

    /// <summary>Kiểm tra giá chào; trả null nếu hợp lệ. myBest = giá thấp nhất trước đó của chính NCC (nếu có).</summary>
    public static string? CheckBid(Auction a, DateTime now, bool invited, decimal? myBest, decimal amount)
    {
        if (!invited) return I18n.T("Quý công ty không được mời tham gia phiên này.");
        if (a.Status != AuctionStatus.Open) return I18n.T("Phiên đấu giá không ở trạng thái đang mở.");
        if (now < a.StartAt) return I18n.T("Phiên đấu giá chưa bắt đầu.");
        if (now >= a.EndAt) return I18n.T("Phiên đấu giá đã kết thúc.");
        if (amount <= 0) return I18n.T("Giá chào phải lớn hơn 0.");
        if (amount != Math.Round(amount, 0)) return I18n.T("Giá chào là số tiền nguyên (đồng).");
        if (amount > a.StartPrice) return I18n.T("Giá chào không được vượt giá khởi điểm {0} đ.", a.StartPrice.ToMoney());
        if (myBest.HasValue && amount > myBest.Value - a.MinDecrement)
            return I18n.T("Giá mới phải thấp hơn giá chào hiện tại của quý công ty ({0} đ) ít nhất {1} đ.", myBest.Value.ToMoney(), a.MinDecrement.ToMoney());
        return null;
    }

    /// <summary>Gia hạn phiên khi có giá chào trong những phút cuối (chống chào sát giờ). Trả true nếu đã gia hạn.</summary>
    public static bool ExtendIfNeeded(Auction a, DateTime now)
    {
        if (a.ExtendMinutes <= 0 || a.ExtensionsUsed >= a.MaxExtensions) return false;
        if (now < a.EndAt.AddMinutes(-a.ExtendWindowMinutes)) return false;
        a.EndAt = a.EndAt.AddMinutes(a.ExtendMinutes); a.ExtensionsUsed++;
        return true;
    }

    public static string? CheckOpen(Auction a, int invitees, DateTime now)
    {
        if (a.Status != AuctionStatus.Draft) return I18n.T("Chỉ mở phiên khi còn là nháp.");
        if (invitees < 2) return I18n.T("Mời ít nhất 2 nhà cung cấp.");
        if (a.StartPrice <= 0) return I18n.T("Nhập giá khởi điểm.");
        if (a.MinDecrement <= 0 || a.MinDecrement >= a.StartPrice) return I18n.T("Bước giá phải > 0 và nhỏ hơn giá khởi điểm.");
        if (a.EndAt <= a.StartAt) return I18n.T("Giờ kết thúc phải sau giờ bắt đầu.");
        if (a.EndAt <= now) return I18n.T("Giờ kết thúc phải ở tương lai.");
        return null;
    }
}

// ===================================================================== C2. RFI / RFP
public static class SourcingScoring
{
    /// <summary>Điểm tổng 0–100 = Σ(trọng số × điểm câu / 10) / Σ trọng số; câu chưa chấm tính 0</summary>
    public static decimal Total(IEnumerable<SourcingQuestion> questions, IEnumerable<SourcingAnswer> answers)
    {
        var qs = questions.ToList(); var w = qs.Sum(q => q.Weight);
        if (w <= 0) return 0;
        var byQ = answers.GroupBy(a => a.QuestionId).ToDictionary(g => g.Key, g => g.First().Score ?? 0);
        return Math.Round(qs.Sum(q => q.Weight * Math.Clamp(byQ.GetValueOrDefault(q.Id), 0, 10) / 10m) * 100m / w, 2);
    }

    public static string? CheckIssue(SourcingEvent e, int invitees, DateTime today)
    {
        if (e.Status != SourcingStatus.Draft) return I18n.T("Chỉ phát hành khi còn là nháp.");
        if (e.Questions.Count == 0) return I18n.T("Thêm ít nhất một câu hỏi.");
        if (invitees == 0) return I18n.T("Mời ít nhất một nhà cung cấp.");
        if (e.Deadline.Date < today) return I18n.T("Hạn phản hồi không được ở quá khứ.");
        return null;
    }

    /// <summary>Kiểm tra bài trả lời của NCC: mọi câu bắt buộc phải có nội dung</summary>
    public static string? CheckResponse(SourcingEvent e, IReadOnlyDictionary<int, string?> answers, DateTime now)
    {
        if (e.Status != SourcingStatus.Open) return I18n.T("Phiên không còn nhận phản hồi.");
        if (now.Date > e.Deadline.Date) return I18n.T("Đã quá hạn phản hồi.");
        var missing = e.Questions.Where(q => q.Required && string.IsNullOrWhiteSpace(answers.GetValueOrDefault(q.Id))).ToList();
        return missing.Count > 0 ? I18n.T("Còn {0} câu bắt buộc chưa trả lời.", missing.Count) : null;
    }
}

// ===================================================================== C3. Rủi ro NCC
public record VendorRiskFactor(string Key, string Label, decimal Points, string Detail);
public record RiskDoc(VendorDocumentType Type, VendorDocumentStatus Status, DateTime? Expiry);
public record RiskFin(int Year, decimal ProfitAfterTax, decimal Equity, decimal TotalDebt, VendorFinancialStatus Status);

public class RiskInput
{
    public VendorStatus Status { get; set; }
    public List<RiskDoc> Documents { get; set; } = new();
    public decimal? EvalAverage { get; set; }
    public int EvalCount { get; set; }
    public int Receipts { get; set; }
    public int LateReceipts { get; set; }
    public decimal SpendShare { get; set; }
    /// <summary>Số lượng đã kiểm tra chất lượng đầu vào và số lượng lỗi trong 12 tháng</summary>
    public decimal Inspected { get; set; }
    public decimal Defect { get; set; }
    /// <summary>Khiếu nại nghiêm trọng đang mở và số khiếu nại quá hạn phản hồi</summary>
    public int OpenSeriousComplaints { get; set; }
    public int OverdueComplaints { get; set; }
    public List<RiskFin> Financials { get; set; } = new();
}

public class RiskResult
{
    public decimal Score { get; set; }
    public RiskLevel Level { get; set; }
    public List<VendorRiskFactor> Factors { get; set; } = new();
}

public static class VendorRisk
{
    public static RiskLevel LevelOf(decimal score) => score switch { < 20 => RiskLevel.Low, < 40 => RiskLevel.Medium, < 65 => RiskLevel.High, _ => RiskLevel.Critical };

    public static RiskResult Score(RiskInput i, DateTime today)
    {
        var f = new List<VendorRiskFactor>();
        void Add(string key, string label, decimal pts, string detail) { if (pts > 0) f.Add(new(key, label, pts, detail)); }

        if (i.Status == VendorStatus.Blacklisted) return new RiskResult { Score = 100, Level = RiskLevel.Critical, Factors = { new("status", I18n.T("Trạng thái NCC"), 100, I18n.T("Đã đưa vào danh sách đen")) } };
        Add("status", I18n.T("Trạng thái NCC"), i.Status == VendorStatus.Suspended ? 30 : i.Status == VendorStatus.Pending ? 10 : 0,
            i.Status == VendorStatus.Suspended ? I18n.T("Đang tạm ngưng") : I18n.T("Chưa được thẩm định"));

        // Hồ sơ pháp lý
        var docPts = 0m; var notes = new List<string>();
        if (!i.Documents.Any(d => d.Type == VendorDocumentType.BusinessLicense && d.Status == VendorDocumentStatus.Verified)) { docPts += 10; notes.Add(I18n.T("chưa có giấy đăng ký doanh nghiệp được xác minh")); }
        var expired = i.Documents.Count(d => d.Expiry.HasValue && d.Expiry.Value.Date < today);
        var soon = i.Documents.Count(d => d.Expiry.HasValue && d.Expiry.Value.Date >= today && d.Expiry.Value.Date <= today.AddDays(30));
        var rejected = i.Documents.Count(d => d.Status == VendorDocumentStatus.Rejected);
        if (expired > 0) { docPts += Math.Min(20, expired * 10); notes.Add(I18n.T("{0} hồ sơ hết hạn", expired)); }
        if (soon > 0) { docPts += Math.Min(10, soon * 5); notes.Add(I18n.T("{0} hồ sơ sắp hết hạn (≤ 30 ngày)", soon)); }
        if (rejected > 0) { docPts += Math.Min(10, rejected * 5); notes.Add(I18n.T("{0} hồ sơ không được chấp nhận", rejected)); }
        Add("docs", I18n.T("Hồ sơ pháp lý"), Math.Min(30, docPts), string.Join("; ", notes));

        // Chất lượng thực hiện
        if (i.EvalCount == 0) Add("eval", I18n.T("Đánh giá hiệu quả"), 3, I18n.T("Chưa có đánh giá nào"));
        else if (i.EvalAverage < 2.5m) Add("eval", I18n.T("Đánh giá hiệu quả"), 20, I18n.T("Điểm trung bình {0}/5 (rất thấp)", i.EvalAverage!.Value.ToString("0.0")));
        else if (i.EvalAverage < 3.5m) Add("eval", I18n.T("Đánh giá hiệu quả"), 10, I18n.T("Điểm trung bình {0}/5 (dưới mức tốt)", i.EvalAverage!.Value.ToString("0.0")));

        // Giao hàng
        if (i.Receipts >= 3)
        {
            var r = (decimal)i.LateReceipts / i.Receipts;
            Add("late", I18n.T("Giao hàng trễ"), r >= 0.4m ? 15 : r >= 0.2m ? 8 : 0, I18n.T("{0}/{1} lần nhận hàng trễ so với ngày giao yêu cầu", i.LateReceipts, i.Receipts));
        }

        // Chất lượng đầu vào (IQC)
        Add("iqc", I18n.T("Chất lượng đầu vào"), QualityRules.RiskPoints(i.Inspected, i.Defect), I18n.T("Lỗi {0}/{1} đơn vị kiểm tra ({2}%) trong 12 tháng", i.Defect.ToString("0.##"), i.Inspected.ToString("0.##"), Math.Round(QualityRules.DefectRate(i.Inspected, i.Defect) * 100, 1)));

        Add("complaint", I18n.T("Khiếu nại"), ComplaintRules.RiskPoints(i.OpenSeriousComplaints, i.OverdueComplaints), I18n.T("{0} khiếu nại nghiêm trọng đang mở, {1} quá hạn phản hồi", i.OpenSeriousComplaints, i.OverdueComplaints));

        // Phụ thuộc
        Add("share", I18n.T("Mức phụ thuộc vào NCC"), i.SpendShare >= 0.30m ? 8 : i.SpendShare >= 0.15m ? 4 : 0, I18n.T("Chiếm {0}% chi tiêu 12 tháng", Math.Round(i.SpendShare * 100, 1)));

        // Tài chính (chỉ tính bản đã xác minh)
        var ver = i.Financials.Where(x => x.Status == VendorFinancialStatus.Verified).OrderByDescending(x => x.Year).ToList();
        if (ver.Count == 0 || ver[0].Year < today.Year - 2) Add("fin", I18n.T("Năng lực tài chính"), 8, I18n.T("Chưa có báo cáo tài chính được xác minh trong 2 năm gần nhất"));
        else
        {
            var x = ver[0]; var fp = 0m; var fn = new List<string>();
            if (x.Equity <= 0) { fp += 20; fn.Add(I18n.T("vốn chủ sở hữu ≤ 0")); }
            else { var de = x.TotalDebt / x.Equity; if (de > 3) { fp += 8; fn.Add(I18n.T("nợ / vốn chủ {0} lần (> 3)", Math.Round(de, 1))); } else if (de > 2) { fp += 4; fn.Add(I18n.T("nợ / vốn chủ {0} lần (> 2)", Math.Round(de, 1))); } }
            if (x.ProfitAfterTax < 0) { fp += 10; fn.Add(I18n.T("lỗ năm {0}", x.Year)); }
            Add("fin", I18n.T("Năng lực tài chính"), Math.Min(28, fp), string.Join("; ", fn));
        }

        var score = Math.Min(100, f.Sum(x => x.Points));
        return new RiskResult { Score = score, Level = LevelOf(score), Factors = f };
    }
}

public record RiskChange(Vendor Vendor, RiskLevel? From, RiskLevel To, decimal Score);

public static class VendorRiskService
{
    /// <summary>Gom dữ liệu để chấm điểm cho các NCC (một lượt truy vấn cho cả nhóm)</summary>
    public static async Task<Dictionary<int, RiskInput>> LoadInputsAsync(EProcDbContext db, IReadOnlyCollection<Vendor> vendors, DateTime today)
    {
        var ids = vendors.Select(v => v.Id).ToList();
        var docs = (await db.VendorDocuments.AsNoTracking().Where(d => ids.Contains(d.VendorId)).Select(d => new { d.VendorId, d.Type, d.Status, d.ExpiryDate }).ToListAsync())
            .GroupBy(d => d.VendorId).ToDictionary(g => g.Key, g => g.Select(d => new RiskDoc(d.Type, d.Status, d.ExpiryDate)).ToList());
        var evals = (await db.VendorEvaluations.AsNoTracking().Where(e => ids.Contains(e.VendorId)).Select(e => new { e.VendorId, e.Quality, e.Delivery, e.Price, e.Service }).ToListAsync())
            .GroupBy(e => e.VendorId).ToDictionary(g => g.Key, g => (Avg: g.Average(e => (e.Quality + e.Delivery + e.Price + e.Service) / 4m), N: g.Count()));
        var since = today.AddMonths(-12);
        var rec = (await db.GoodsReceipts.AsNoTracking().Where(r => r.ReceiptDate >= since && r.PurchaseOrder!.VendorId != null && ids.Contains(r.PurchaseOrder.VendorId.Value))
                .Select(r => new { V = r.PurchaseOrder!.VendorId!.Value, Late = r.ReceiptDate > r.PurchaseOrder.DeliveryDate }).ToListAsync())
            .GroupBy(r => r.V).ToDictionary(g => g.Key, g => (N: g.Count(), Late: g.Count(r => r.Late)));
        var spend = (await db.PurchaseOrders.AsNoTracking().Where(p => p.VendorId != null && p.OrderDate >= since && p.Status >= PoStatus.Approved && p.Status != PoStatus.Cancelled)
                .Select(p => new { V = p.VendorId!.Value, p.SubTotal }).ToListAsync());
        var total = spend.Sum(s => s.SubTotal);
        var byVendor = spend.GroupBy(s => s.V).ToDictionary(g => g.Key, g => g.Sum(s => s.SubTotal));
        var iqc = (await db.QualityInspectionLines.AsNoTracking().Where(l => ids.Contains(l.QualityInspection!.VendorId) && l.QualityInspection.Status != InspectionStatus.Pending && l.QualityInspection.InspectedAt >= since)
                .Select(l => new { V = l.QualityInspection!.VendorId, l.QuantityInspected, l.QuantityDefect }).ToListAsync())
            .GroupBy(x => x.V).ToDictionary(g => g.Key, g => (Ins: g.Sum(x => x.QuantityInspected), Def: g.Sum(x => x.QuantityDefect)));
        var cmp = (await db.VendorComplaints.AsNoTracking().Where(c => ids.Contains(c.VendorId) && (c.Status == ComplaintStatus.Sent || c.Status == ComplaintStatus.Responded)).Select(c => new { c.VendorId, c.Severity, c.Status, c.ResponseDueDate }).ToListAsync())
            .GroupBy(c => c.VendorId).ToDictionary(g => g.Key, g => (Serious: g.Count(c => c.Severity != ComplaintSeverity.Minor), Over: g.Count(c => ComplaintRules.IsOverdue(c.Status, c.ResponseDueDate, DateTime.Today))));
        var fins = (await db.VendorFinancials.AsNoTracking().Where(f => ids.Contains(f.VendorId)).ToListAsync())
            .GroupBy(f => f.VendorId).ToDictionary(g => g.Key, g => g.Select(f => new RiskFin(f.Year, f.ProfitAfterTax, f.Equity, f.TotalDebt, f.Status)).ToList());
        return vendors.ToDictionary(v => v.Id, v => new RiskInput
        {
            Status = v.Status, Documents = docs.GetValueOrDefault(v.Id) ?? new(),
            EvalAverage = evals.TryGetValue(v.Id, out var e) ? Math.Round(e.Avg, 2) : null, EvalCount = evals.TryGetValue(v.Id, out e) ? e.N : 0,
            Receipts = rec.TryGetValue(v.Id, out var r) ? r.N : 0, LateReceipts = rec.TryGetValue(v.Id, out r) ? r.Late : 0,
            SpendShare = total > 0 ? byVendor.GetValueOrDefault(v.Id) / total : 0, Financials = fins.GetValueOrDefault(v.Id) ?? new(),
            Inspected = iqc.TryGetValue(v.Id, out var q) ? q.Ins : 0, Defect = iqc.TryGetValue(v.Id, out q) ? q.Def : 0,
            OpenSeriousComplaints = cmp.TryGetValue(v.Id, out var cm) ? cm.Serious : 0, OverdueComplaints = cmp.TryGetValue(v.Id, out cm) ? cm.Over : 0
        });
    }

    public static string Serialize(IEnumerable<VendorRiskFactor> f) => JsonSerializer.Serialize(f);
    public static List<VendorRiskFactor> Parse(string? json) { try { return JsonSerializer.Deserialize<List<VendorRiskFactor>>(json ?? "[]") ?? new(); } catch (JsonException) { return new(); } }

    /// <summary>Chấm lại toàn bộ NCC, lưu ảnh chụp khi điểm đổi hoặc đã quá 7 ngày; trả các NCC vừa chuyển lên mức Cao / Nghiêm trọng</summary>
    public static async Task<List<RiskChange>> RefreshAsync(EProcDbContext db, DateTime now, bool force = false)
    {
        var vendors = await db.Vendors.ToListAsync();
        var inputs = await LoadInputsAsync(db, vendors, now.Date);
        var last = (await db.VendorRiskSnapshots.AsNoTracking().OrderByDescending(s => s.ComputedAt).Take(vendors.Count * 3 + 10).ToListAsync())
            .GroupBy(s => s.VendorId).ToDictionary(g => g.Key, g => g.First());
        var changes = new List<RiskChange>();
        foreach (var v in vendors)
        {
            var res = VendorRisk.Score(inputs[v.Id], now.Date);
            last.TryGetValue(v.Id, out var prev);
            if (prev != null && !force && prev.Score == res.Score && prev.Level == res.Level && (now - prev.ComputedAt).TotalDays < 7) continue;
            db.VendorRiskSnapshots.Add(new VendorRiskSnapshot { VendorId = v.Id, ComputedAt = now, Score = res.Score, Level = res.Level, Factors = Serialize(res.Factors) });
            if (res.Level >= RiskLevel.High && (prev == null ? false : prev.Level < RiskLevel.High)) changes.Add(new RiskChange(v, prev.Level, res.Level, res.Score));
        }
        await db.SaveChangesAsync();
        return changes;
    }
}
