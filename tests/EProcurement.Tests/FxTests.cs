using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class FxTests
{
    private static ExchangeRate R(string c, int month, int day, decimal rate) => new() { Currency = c, Date = new DateTime(2026, month, day), Rate = rate };

    [Fact]
    public void Pick_uses_latest_rate_not_after_the_date_then_earliest_after()
    {
        var rates = new[] { R("USD", 1, 10, 25_000), R("USD", 3, 1, 25_400), R("USD", 6, 1, 26_000), R("EUR", 2, 1, 27_000) };
        Assert.Equal(25_400, Fx.Pick(rates, "usd", new DateTime(2026, 5, 20))!.Rate);                    // không phân biệt hoa thường
        Assert.Equal(26_000, Fx.Pick(rates, "USD", new DateTime(2026, 6, 1))!.Rate);                     // đúng ngày
        Assert.Equal(25_000, Fx.Pick(rates, "USD", new DateTime(2026, 1, 1))!.Rate);                     // trước mọi bản ghi → bản sớm nhất
        Assert.Null(Fx.Pick(rates, "JPY", new DateTime(2026, 5, 20)));
    }

    [Theory]
    [InlineData("USD", true)] [InlineData("eur", false)] [InlineData("VND", false)] [InlineData("US", false)] [InlineData("USDT", false)] [InlineData(null, false)] [InlineData("U5D", false)]
    public void Currency_code_validation(string? code, bool ok) => Assert.Equal(ok, Fx.ValidCode(code));

    [Fact]
    public void Exposure_is_unpaid_foreign_times_rate_change()
    {
        var c = new Contract { ForeignCurrency = "USD", ForeignAmount = 100_000, ExchangeRateAtSigning = 25_000, Value = 2_500_000_000 };
        var today = new DateTime(2026, 7, 1);
        var e = Fx.Exposure(c, 0.4m, new ExchangeRate { Currency = "USD", Rate = 25_500, Date = new DateTime(2026, 6, 28) }, today);
        Assert.Equal(60_000, e.UnpaidForeign); Assert.Equal(1_500_000_000, e.AtSigningVnd); Assert.Equal(1_530_000_000, e.AtCurrentVnd);
        Assert.Equal(30_000_000, e.Difference); Assert.False(e.Stale);                                   // tỷ giá tăng → phải trả thêm
        Assert.True(Fx.Exposure(c, 0.4m, new ExchangeRate { Rate = 25_500, Date = new DateTime(2026, 6, 1) }, today).Stale);   // tỷ giá cũ > 7 ngày
        var none = Fx.Exposure(c, 0, null, today);
        Assert.True(none.Stale); Assert.Equal(0, none.Difference);
        Assert.Equal(-50_000_000, Fx.Exposure(c, 0, new ExchangeRate { Rate = 24_500, Date = today }, today).Difference);       // tỷ giá giảm → có lợi
        Assert.Equal(0, Fx.Exposure(c, 1.5m, new ExchangeRate { Rate = 30_000, Date = today }, today).UnpaidForeign);              // đã trả đủ
    }

    [Fact]
    public void ToVnd_rounds_to_whole_dong() => Assert.Equal(12_346, Fx.ToVnd(0.5m, 24_691.4m));
}
