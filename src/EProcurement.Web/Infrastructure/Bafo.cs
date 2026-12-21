using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Giá chào cuối do NCC gửi trên cổng (niêm phong đến khi người mua mở)</summary>
public record FinalOfferPayload(int RfqVendorId, List<QuoteLinePayload> Lines, string? Note);

/// <summary>
/// Chào giá cuối (BAFO) sau khi mở báo giá: mời các NCC có báo giá hợp lệ chào lại một lần, có hạn nộp, niêm phong;
/// giá chào lại không được cao hơn lần đầu. NCC không chào lại giữ giá lần đầu. Thuần (trừ phần đọc CSDL) để kiểm thử.
/// </summary>
public static class Bafo
{
    public static bool Running(Rfq r) => r.BafoDeadline != null && r.BafoOpenedAt == null;
    public static bool Done(Rfq r) => r.BafoOpenedAt != null;

    public static string? StartProblem(Rfq r, IReadOnlyCollection<int> rfqVendorIds, DateTime deadline, DateTime now)
    {
        if (r.Status != RfqStatus.Opened) return "Chỉ mời chào giá cuối khi RFQ đã mở báo giá và chưa có kết quả.";
        if (r.BafoDeadline != null) return "RFQ đã có một vòng chào giá cuối.";
        if (!RfqEvaluation.AllTechnicallyEvaluated(r)) return "Đánh giá kỹ thuật tất cả báo giá trước khi mời chào giá cuối.";
        var valid = RfqEvaluation.Evaluate(r).Where(s => s.Valid).Select(s => s.Quote.Id).ToHashSet();
        if (rfqVendorIds.Count == 0) return "Chọn ít nhất một nhà cung cấp.";
        if (rfqVendorIds.Any(id => !valid.Contains(id))) return "Chỉ mời được nhà cung cấp có báo giá hợp lệ.";
        if (deadline <= now) return "Hạn chào giá cuối phải sau thời điểm hiện tại.";
        if (deadline > now.AddDays(30)) return "Hạn chào giá cuối tối đa 30 ngày.";
        return null;
    }

    /// <summary>Mở được giá chào cuối: đã qua hạn, hoặc mọi NCC được mời đã chào lại</summary>
    public static bool CanOpen(Rfq r, DateTime now) => Running(r) && (now >= r.BafoDeadline!.Value || r.Vendors.Where(v => v.BafoInvited).All(v => v.BafoResponded));

    /// <summary>Kiểm giá chào cuối: đủ mọi dòng đã chào lần đầu, không thêm dòng mới, không cao hơn giá lần đầu</summary>
    public static string? PriceProblem(RfqVendor rv, IReadOnlyDictionary<int, decimal> prices)
    {
        var quoted = rv.QuoteLines.Where(q => (q.OriginalUnitPrice ?? q.UnitPrice) > 0).ToList();
        foreach (var q in quoted)
        {
            if (!prices.TryGetValue(q.RfqLineId, out var p) || p <= 0) return I18n.T("Nhập giá chào cuối cho mọi dòng đã chào lần đầu.");
            var orig = q.OriginalUnitPrice ?? q.UnitPrice;
            if (Math.Round(p, 0) > orig) return I18n.T("Giá chào cuối không được cao hơn giá lần đầu ({0} đ).", orig.ToMoney());
        }
        if (prices.Any(kv => kv.Value > 0 && quoted.All(q => q.RfqLineId != kv.Key))) return I18n.T("Không chào thêm dòng chưa chào lần đầu.");
        return null;
    }

    /// <summary>Giữ lại giá lần đầu khi mời chào lại</summary>
    public static void Snapshot(RfqVendor rv)
    {
        rv.BafoInvited = true; rv.OriginalTotalAmount = rv.TotalAmount;
        foreach (var q in rv.QuoteLines) q.OriginalUnitPrice = q.UnitPrice;
    }

    /// <summary>Áp giá chào cuối vào báo giá</summary>
    public static void Apply(RfqVendor rv, IReadOnlyDictionary<int, decimal> prices, IReadOnlyDictionary<int, decimal> quantities, DateTime at)
    {
        foreach (var q in rv.QuoteLines)
            if (prices.TryGetValue(q.RfqLineId, out var p) && p > 0)
            {
                q.UnitPrice = Math.Round(p, 0); q.Amount = Math.Round(q.UnitPrice * quantities.GetValueOrDefault(q.RfqLineId), 0);
            }
        rv.TotalAmount = rv.QuoteLines.Sum(q => q.Amount);
        rv.BafoResponded = true; rv.BafoAt = at;
    }

    /// <summary>Tổng giá thấp nhất (gồm VAT) trong các báo giá hợp lệ trước và sau chào lại</summary>
    public static (decimal Before, decimal After) BestTotals(Rfq r)
    {
        var valid = RfqEvaluation.Evaluate(r).Where(s => s.Valid).Select(s => s.Quote).ToList();
        if (valid.Count == 0) return (0, 0);
        decimal G(RfqVendor v, decimal total) => Math.Round(total * (1 + v.VatPercent / 100m), 0);
        return (valid.Min(v => G(v, v.OriginalTotalAmount ?? v.TotalAmount)), valid.Min(v => G(v, v.TotalAmount)));
    }
}

/// <summary>Rủi ro và năng lực của NCC tại thời điểm chọn kết quả</summary>
public record VendorStanding(int VendorId, RiskLevel? Risk, decimal? RiskScore, string Grade, string GradeLabel, decimal? OnTimePercent)
{
    /// <summary>Lý do cần cân nhắc theo thiết lập (rủi ro từ mức ngưỡng trở lên, hoặc xếp loại thuộc nhóm cần lưu ý); null = không</summary>
    public string? Concern(PurchaseCheckSettings s)
    {
        var parts = new List<string>();
        if (Risk is RiskLevel lv && lv >= s.RiskLevelThreshold) parts.Add(I18n.T("rủi ro {0}", I18n.T(lv.GetDisplayName()).ToLowerInvariant()));
        var low = (s.ConcernGrades ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (low.Any(g => string.Equals(g, Grade, StringComparison.OrdinalIgnoreCase))) parts.Add(I18n.T("xếp loại {0}", Grade));
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    public static async Task<Dictionary<int, VendorStanding>> LoadAsync(EProcDbContext db, IReadOnlyCollection<int> vendorIds)
    {
        var ids = vendorIds.Distinct().ToList();
        var snaps = (await db.VendorRiskSnapshots.AsNoTracking().Where(s => ids.Contains(s.VendorId)).ToListAsync())
            .GroupBy(s => s.VendorId).ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.ComputedAt).First());
        var levels = await SupplierScorecard.LevelsAsync(db);
        var scores = (await SupplierScorecard.BuildAsync(db, DateTime.Today.AddMonths(-12), DateTime.Today)).Where(s => ids.Contains(s.Vendor.Id)).ToDictionary(s => s.Vendor.Id);
        return ids.ToDictionary(id => id, id =>
        {
            var sc = scores.GetValueOrDefault(id); var sn = snaps.GetValueOrDefault(id);
            var grade = sc?.Grade ?? "—";
            return new VendorStanding(id, sn?.Level, sn?.Score, grade, sc?.GradeLabel ?? SupplierScorecard.GradeText(grade, levels), sc?.OnTimePercent);
        });
    }
}
