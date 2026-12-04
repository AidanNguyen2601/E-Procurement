using System.Text.RegularExpressions;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Vị thế ngoại tệ của một hợp đồng: phần còn phải trả theo ngoại tệ, giá trị VND theo tỷ giá hiện tại, chênh lệch so với tỷ giá khi ký</summary>
public record FxExposure(Contract Contract, decimal UnpaidForeign, decimal AtSigningVnd, decimal AtCurrentVnd, decimal Difference, decimal? CurrentRate, DateTime? RateDate, bool Stale);

public static class Fx
{
    public const string Base = "VND";
    private static readonly Regex Code = new("^[A-Z]{3}$");

    public static bool ValidCode(string? c) => c != null && Code.IsMatch(c) && c != Base;

    /// <summary>Tỷ giá áp dụng cho một ngày: bản ghi gần nhất không muộn hơn ngày đó (nếu chưa có thì bản sớm nhất sau đó)</summary>
    public static ExchangeRate? Pick(IEnumerable<ExchangeRate> rates, string currency, DateTime date)
    {
        var l = rates.Where(r => r.Currency.Equals(currency, StringComparison.OrdinalIgnoreCase)).ToList();
        return l.Where(r => r.Date.Date <= date.Date).OrderByDescending(r => r.Date).FirstOrDefault() ?? l.OrderBy(r => r.Date).FirstOrDefault(r => r.Date.Date > date.Date);
    }

    public static decimal ToVnd(decimal foreign, decimal rate) => Math.Round(foreign * rate, 0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Vị thế: phần chưa thanh toán (theo tỷ lệ giá trị đã chi trên giá trị hợp đồng gồm VAT) × tỷ giá hiện tại − × tỷ giá khi ký.
    /// Dương: phải trả nhiều VND hơn dự kiến (tỷ giá tăng); âm: có lợi.
    /// </summary>
    public static FxExposure Exposure(Contract c, decimal paidRatio, ExchangeRate? current, DateTime today, int staleDays = 7)
    {
        var foreign = c.ForeignAmount ?? 0; var signing = c.ExchangeRateAtSigning ?? 0;
        var unpaid = Math.Round(foreign * (1 - Math.Clamp(paidRatio, 0, 1)), 2);
        var atSign = ToVnd(unpaid, signing);
        var atCur = current == null ? atSign : ToVnd(unpaid, current.Rate);
        return new(c, unpaid, atSign, atCur, atCur - atSign, current?.Rate, current?.Date, current == null || (today - current.Date.Date).Days > staleDays);
    }

    /// <summary>Phần đã thanh toán / giá trị hợp đồng gồm VAT (tính trên số tiền thực chi + đang đề nghị, không kể tạm ứng đã trừ lần sau)</summary>
    public static async Task<decimal> PaidRatioAsync(EProcDbContext db, Contract c)
    {
        var gross = Math.Round(c.Value * (1 + c.VatPercent / 100m), 0);
        if (gross <= 0) return 0;
        var paid = await db.Payments.AsNoTracking().Where(p => p.ContractId == c.Id && p.Status == PaymentStatus.Paid).SumAsync(p => (decimal?)p.NetAmount) ?? 0;
        return Math.Clamp(paid / gross, 0, 1);
    }
}
