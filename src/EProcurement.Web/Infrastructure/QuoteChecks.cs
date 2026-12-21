using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Giá đánh giá của một báo giá (gồm VAT): giá chào + chi phí kèm − lợi ích trả chậm + quy đổi bảo hành thiếu</summary>
public record QuoteCost(decimal Offer, decimal Extras, decimal FinancingBenefit, decimal WarrantyAdjustment)
{
    public decimal Evaluated => Offer + Extras - FinancingBenefit + WarrantyAdjustment;
}

public static class QuoteChecks
{
    /// <summary>
    /// Giá đánh giá (thuần để kiểm thử). Lợi ích trả chậm = (giá + chi phí kèm) × chi phí vốn năm × số ngày trả chậm / 365.
    /// Bảo hành thiếu = (giá + chi phí kèm) × % mỗi tháng × số tháng thiếu so với yêu cầu; không ghi số tháng bảo hành → coi là 0.
    /// </summary>
    public static QuoteCost Cost(RfqVendor q, Rfq r)
    {
        var vat = 1 + q.VatPercent / 100m;
        var offer = q.GrandTotal; var extras = Math.Round(q.ExtraCosts * vat, 0);
        var basis = offer + extras;
        var fin = q.PaymentDays is int d && d > 0 && r.CostOfFundsPercent > 0 ? Math.Round(basis * r.CostOfFundsPercent / 100m * d / 365m, 0) : 0;
        var short_ = r.RequiredWarrantyMonths is int need && need > (q.WarrantyMonths ?? 0) ? need - (q.WarrantyMonths ?? 0) : 0;
        var war = short_ > 0 && r.WarrantyPenaltyPercent > 0 ? Math.Round(basis * r.WarrantyPenaltyPercent / 100m * short_, 0) : 0;
        return new QuoteCost(offer, extras, fin, war);
    }

    /// <summary>Báo giá còn hiệu lực đến ngày <paramref name="on"/> (không ghi hiệu lực = không xét)</summary>
    public static bool Expired(RfqVendor q, DateTime on) => q.ValidUntil is DateTime v && v.Date < on.Date;

    /// <summary>Hiệu lực ngắn hơn yêu cầu tối thiểu của RFQ → câu lỗi</summary>
    public static string? ValidityProblem(DateTime? validUntil, Rfq r)
    {
        if (validUntil is DateTime v && v.Date < r.Deadline.Date) return I18n.T("Ngày hết hiệu lực báo giá không được trước hạn nộp {0}.", r.Deadline.ToString("dd/MM/yyyy"));
        if (r.MinValidityDays is int n && n > 0)
        {
            if (validUntil == null) return I18n.T("Ghi ngày hết hiệu lực báo giá (tối thiểu {0} ngày sau hạn nộp).", n);
            if (validUntil.Value.Date < r.Deadline.Date.AddDays(n)) return I18n.T("Báo giá phải có hiệu lực ít nhất đến {0} ({1} ngày sau hạn nộp).", r.Deadline.Date.AddDays(n).ToString("dd/MM/yyyy"), n);
        }
        return null;
    }

    /// <summary>Đơn giá thấp / cao bất thường so với trung vị các báo giá hợp lệ khác của dòng và giá mua gần nhất (cùng đơn vị dòng)</summary>
    /// <returns>null = bình thường; "low" / "high" kèm câu giải thích</returns>
    public static (string Kind, string Text)? LineFlag(decimal price, IReadOnlyList<decimal> others, decimal? lastPrice, PurchaseCheckSettings s)
    {
        if (price <= 0) return null;
        var med = Median(others.Where(p => p > 0).ToList());
        if (med is decimal m && m > 0)
        {
            var d = (price - m) / m * 100m;
            if (d <= -s.AbnormalLowPercent) return ("low", I18n.T("Thấp hơn trung vị các báo giá khác {0}%", Math.Round(-d, 1).ToString("0.#")));
            if (d >= s.AbnormalHighPercent) return ("high", I18n.T("Cao hơn trung vị các báo giá khác {0}%", Math.Round(d, 1).ToString("0.#")));
        }
        if (lastPrice is decimal last && last > 0)
        {
            var d = (price - last) / last * 100m;
            if (d <= -s.AbnormalLowPercent) return ("low", I18n.T("Thấp hơn lần mua gần nhất {0}%", Math.Round(-d, 1).ToString("0.#")));
            if (d > s.PriceAlertPercent) return ("high", I18n.T("Cao hơn lần mua gần nhất {0}%", Math.Round(d, 1).ToString("0.#")));
        }
        return null;
    }

    public static decimal? Median(IReadOnlyList<decimal> v)
    {
        if (v.Count == 0) return null;
        var s = v.OrderBy(x => x).ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
    }

    /// <summary>Tổng giá chào thấp bất thường so với trung vị tổng các báo giá hợp lệ khác</summary>
    public static bool TotalTooLow(decimal total, IReadOnlyList<decimal> otherTotals, PurchaseCheckSettings s) =>
        total > 0 && Median(otherTotals.Where(t => t > 0).ToList()) is decimal m && m > 0 && (total - m) / m * 100m <= -s.AbnormalLowPercent;
}
