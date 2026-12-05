using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Xunit;

namespace EProcurement.Tests;

public class CashFlowRulesTests
{
    [Fact]
    public void EffectiveTermPrefersInvoiceOverride()
    {
        Assert.Null(CashFlowRules.EffectiveTerm(null, null, 0, 0));
        Assert.Null(CashFlowRules.EffectiveTerm(null, null, 2, 0));
        Assert.Equal(new DiscountTerm(2, 10), CashFlowRules.EffectiveTerm(null, null, 2, 10));
        Assert.Equal(new DiscountTerm(1, 5), CashFlowRules.EffectiveTerm(1, 5, 2, 10));
        Assert.Null(CashFlowRules.EffectiveTerm(0, 5, 2, 10)); // hóa đơn đặt 0% = tắt chiết khấu
    }

    [Fact]
    public void AnnualizedReturnClassic2_10Net30()
    {
        Assert.Equal(37.2m, CashFlowRules.AnnualizedReturn(2, 10, 30));
        Assert.Equal(0, CashFlowRules.AnnualizedReturn(2, 30, 30));
        Assert.Equal(0, CashFlowRules.AnnualizedReturn(0, 10, 30));
        Assert.Equal(1_000_000, CashFlowRules.Saving(50_000_000, 2));
    }

    [Fact]
    public void AdviceDependsOnDeadlineAndCostOfFunds()
    {
        var inv = new DateTime(2026, 12, 1); var t = new DiscountTerm(2, 10);
        Assert.Equal(DiscountAdvice.Take, CashFlowRules.Advise(t, inv, 30, new DateTime(2026, 12, 11), 10));
        Assert.Equal(DiscountAdvice.Expired, CashFlowRules.Advise(t, inv, 30, new DateTime(2026, 12, 12), 10));
        Assert.Equal(DiscountAdvice.Skip, CashFlowRules.Advise(t, inv, 30, new DateTime(2026, 12, 5), 50));
        Assert.Equal(DiscountAdvice.NoTerm, CashFlowRules.Advise(null, inv, 30, inv, 10));
    }

    [Fact]
    public void ForecastBucketsByWeek()
    {
        var today = new DateTime(2026, 12, 1);
        var items = new[]
        {
            new CashItem(today.AddDays(-3), 100, "Hóa đơn", "A", ""), new CashItem(today, 10, "Hóa đơn", "B", ""), new CashItem(today.AddDays(6), 20, "Đề nghị thanh toán", "C", ""),
            new CashItem(today.AddDays(7), 30, "Cam kết hợp đồng", "D", ""), new CashItem(today.AddDays(60), 40, "Hóa đơn", "E", "")
        };
        var b = CashFlowRules.Forecast(items, today, 2);
        Assert.Equal(4, b.Count);
        Assert.Equal(100, b[0].Total); Assert.Equal(30, b[1].Total); Assert.Equal(30, b[2].Commitments); Assert.Equal(40, b[3].Total);
        Assert.Equal(items.Sum(i => i.Amount), b.Sum(x => x.Total));
    }
}

public class KraljicRulesTests
{
    [Fact]
    public void RiskScoreWeightsAndMissingVendorScore()
    {
        Assert.Equal(100m, KraljicRules.RiskScore(1, 100, 100));
        Assert.Equal(0m, KraljicRules.RiskScore(10, 0, 0));
        Assert.Equal(Math.Round((100m * 40 + 50 * 35) / 75m, 1), KraljicRules.RiskScore(1, 50, -1));
        Assert.True(KraljicRules.RiskScore(2, 80, 60) >= KraljicRules.RiskThreshold);
    }

    [Fact]
    public void ClassifyFourQuadrants()
    {
        Assert.Equal(KraljicQuadrant.Strategic, KraljicRules.Classify(true, true));
        Assert.Equal(KraljicQuadrant.Leverage, KraljicRules.Classify(true, false));
        Assert.Equal(KraljicQuadrant.Bottleneck, KraljicRules.Classify(false, true));
        Assert.Equal(KraljicQuadrant.NonCritical, KraljicRules.Classify(false, false));
        Assert.True(KraljicRules.HighImpact("A", 1)); Assert.True(KraljicRules.HighImpact("C", 12)); Assert.False(KraljicRules.HighImpact("B", 4));
    }

    [Fact]
    public void AnalyzeRanksAndAppliesOverride()
    {
        var inputs = new[]
        {
            new KraljicInput("Máy chủ", 800, 1, 100, 70), new KraljicInput("Văn phòng phẩm", 90, 8, 20, 10), new KraljicInput("Vật tư lẻ", 60, 1, 100, -1), new KraljicInput("Không chi", 0, 1, 100, 0)
        };
        var r = KraljicRules.Analyze(inputs);
        Assert.Equal(3, r.Count); Assert.Equal("Máy chủ", r[0].Category);
        Assert.Equal(KraljicQuadrant.Strategic, r[0].Final); Assert.Equal("A", r[0].AbcClass);
        Assert.Equal(KraljicQuadrant.NonCritical, r[1].Final);
        Assert.Equal(KraljicQuadrant.Bottleneck, r[2].Final);
        var ov = new Dictionary<string, KraljicOverride> { ["Văn phòng phẩm"] = new() { Quadrant = KraljicQuadrant.Leverage, Note = "x" } };
        var r2 = KraljicRules.Analyze(inputs, ov);
        Assert.Equal(KraljicQuadrant.Leverage, r2[1].Final); Assert.True(r2[1].Overridden); Assert.Equal(KraljicQuadrant.NonCritical, r2[1].Auto);
        Assert.NotNull(KraljicRules.ValidateOverride(" ")); Assert.Null(KraljicRules.ValidateOverride("lý do"));
        Assert.Empty(KraljicRules.Analyze(Array.Empty<KraljicInput>()));
    }
}

public class RfxRulesTests
{
    private static RfxRules.ItemInput It(string t, int w = 0) => new("P", t, RfxAnswerType.Text, true, w);

    [Fact]
    public void ValidateRules()
    {
        Assert.NotNull(RfxRules.Validate("", RfxKind.RFQ, new[] { It("a") }));
        Assert.NotNull(RfxRules.Validate("x", RfxKind.RFQ, new[] { It(" ") }));
        Assert.NotNull(RfxRules.Validate("x", RfxKind.RFQ, new[] { It("a", 50) }));
        Assert.NotNull(RfxRules.Validate("x", RfxKind.RFP, new[] { It("a", 50), It("b", 40) }));
        Assert.Null(RfxRules.Validate("x", RfxKind.RFP, new[] { It("a", 60), It("b", 40) }));
        Assert.Null(RfxRules.Validate("x", RfxKind.RFP, new[] { It("a"), It("b") }));
        Assert.NotNull(RfxRules.Validate("x", RfxKind.RFQ, new[] { It(new string('a', 501)) }));
        Assert.NotNull(RfxRules.Validate("x", RfxKind.RFP, new[] { It("a", -5), It("b", 105) }));
    }

    [Fact]
    public void DefaultsAreValidAndRender()
    {
        foreach (var t in RfxRules.Defaults())
            Assert.Null(RfxRules.Validate(t.Name, t.Kind, t.Items.Select(i => new RfxRules.ItemInput(i.Section, i.Text, i.AnswerType, i.Required, i.Weight))));
        var rfp = RfxRules.Defaults().Single(t => t.Kind == RfxKind.RFP);
        var text = RfxRules.Render(rfp);
        Assert.StartsWith("[RFP]", text); Assert.Contains("I. Giải pháp", text); Assert.Contains("trọng số 30%", text); Assert.Contains("Điều kiện chung:", text);
        Assert.Contains("bắt buộc", text);
        Assert.Equal(100, rfp.Items.Sum(i => i.Weight));
    }

    [Fact]
    public void CloneKeepsItemsAndRenamesCopy()
    {
        var src = RfxRules.Defaults()[0]; var c = RfxRules.Clone(src, 7);
        Assert.EndsWith("(bản sao)", c.Name); Assert.Equal(src.Items.Count, c.Items.Count); Assert.Equal(7, c.CreatedById); Assert.NotSame(src.Items.First(), c.Items.First());
    }
}

public class EarlyDiscountRulesTests
{
    [Fact]
    public void ComputeAppliesWithinDeadlineAndCapsAtNet()
    {
        var inv = new DateTime(2026, 12, 1); var t = new DiscountTerm(2, 10);
        var (r, e) = EarlyDiscountRules.Compute(t, inv, 50_000_000, 48_000_000, new DateTime(2026, 12, 11));
        Assert.Null(e); Assert.Equal(1_000_000, r!.Amount); Assert.Equal(new DateTime(2026, 12, 11), r.Deadline);
        var (capped, _) = EarlyDiscountRules.Compute(t, inv, 50_000_000, 400_000, inv);
        Assert.Equal(400_000, capped!.Amount);
    }

    [Fact]
    public void ComputeRejectsExpiredNoTermAndZero()
    {
        var inv = new DateTime(2026, 12, 1); var t = new DiscountTerm(2, 10);
        Assert.NotNull(EarlyDiscountRules.Compute(t, inv, 100, 100, new DateTime(2026, 12, 12)).Error);
        Assert.NotNull(EarlyDiscountRules.Compute(null, inv, 100, 100, inv).Error);
        Assert.NotNull(EarlyDiscountRules.Compute(t, inv, 100, 0, inv).Error);
    }

    [Fact]
    public void PaidDateCheck()
    {
        var dl = new DateTime(2026, 12, 11);
        Assert.Null(EarlyDiscountRules.CheckPaidDate(1000, dl, new DateTime(2026, 12, 11)));
        Assert.NotNull(EarlyDiscountRules.CheckPaidDate(1000, dl, new DateTime(2026, 12, 12)));
        Assert.Null(EarlyDiscountRules.CheckPaidDate(0, dl, new DateTime(2027, 1, 1)));
        Assert.Null(EarlyDiscountRules.CheckPaidDate(1000, null, new DateTime(2027, 1, 1)));
    }
}
