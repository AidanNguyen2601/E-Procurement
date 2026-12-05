using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class WithholdingCalcTests
{
    private static readonly List<WithholdingRule> R = WithholdingCalc.Defaults();

    [Fact]
    public void Domestic_vendor_has_no_withholding() =>
        Assert.Equal(0, WithholdingCalc.Compute(TaxProfile.Domestic, null, 100_000_000, R).Total);

    [Fact]
    public void ForeignContractor_uses_rates_by_supply_kind()
    {
        var svc = WithholdingCalc.Compute(TaxProfile.ForeignContractor, SupplyKind.Services, 100_000_000, R);
        Assert.Equal(5_000_000, svc.Vat); Assert.Equal(5_000_000, svc.IncomeTax); Assert.Equal(10_000_000, svc.Total);
        var goods = WithholdingCalc.Compute(TaxProfile.ForeignContractor, SupplyKind.Goods, 100_000_000, R);
        Assert.Equal(1_000_000, goods.Vat); Assert.Equal(1_000_000, goods.IncomeTax);
        Assert.Equal(10_000_000, WithholdingCalc.Compute(TaxProfile.ForeignContractor, null, 100_000_000, R).Total); // mặc định dịch vụ
    }

    [Fact]
    public void ResidentIndividual_only_above_threshold_and_nonresident_always()
    {
        Assert.Equal(0, WithholdingCalc.Compute(TaxProfile.IndividualResident, null, 1_999_999, R).Total);
        Assert.Equal(200_000, WithholdingCalc.Compute(TaxProfile.IndividualResident, null, 2_000_000, R).IncomeTax);
        Assert.Equal(200_000, WithholdingCalc.Compute(TaxProfile.IndividualNonResident, null, 1_000_000, R).IncomeTax);
    }

    [Fact]
    public void Inactive_or_missing_rule_means_no_withholding_and_amount_must_be_positive()
    {
        var off = WithholdingCalc.Defaults(); off.ForEach(x => x.IsActive = false);
        Assert.Equal(0, WithholdingCalc.Compute(TaxProfile.ForeignContractor, SupplyKind.Goods, 100, off).Total);
        Assert.Equal(0, WithholdingCalc.Compute(TaxProfile.ForeignContractor, SupplyKind.Goods, 0, R).Total);
        Assert.Equal(0, WithholdingCalc.Compute(TaxProfile.ForeignContractor, SupplyKind.Goods, 100, new List<WithholdingRule>()).Total);
    }
}
