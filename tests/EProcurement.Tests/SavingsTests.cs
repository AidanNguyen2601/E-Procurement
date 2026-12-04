using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class SavingsTests
{
    private static PackageActualsView View(decimal est, decimal award, bool selected = true, ProcurementMethod m = ProcurementMethod.OpenTender, decimal budget = 0, decimal estForActual = 0, decimal actual = 0)
    {
        var p = new ProcurementPackage { Id = 5, Number = "GM-1", Title = "Gói thử", Budget = budget, Method = m, Field = "Hàng hóa", CreatedAt = new DateTime(2026, 3, 1) };
        p.PurchaseRequests.Add(new PurchaseRequest { Department = "Phòng A" });
        return new PackageActualsView { Package = p, HasSelection = selected, Result = new BoqActualsResult { EstTotal = est, AwardPrice = award, EstForActualTotal = estForActual, ActualTotal = actual } };
    }

    [Fact]
    public void Draft_uses_estimate_as_baseline_and_method_decides_type()
    {
        var d = Savings.Draft(View(1_000_000, 920_000))!;
        Assert.Equal(1_000_000, d.Baseline); Assert.Equal(920_000, d.NewAmount); Assert.Equal(80_000, d.Identified);
        Assert.Equal(SavingsType.Competition, d.Type); Assert.Equal("Phòng A", d.Department); Assert.Equal("Hàng hóa", d.CategoryName); Assert.True(d.IsAuto);
        Assert.Equal(SavingsType.Negotiation, Savings.Draft(View(1_000_000, 950_000, m: ProcurementMethod.DirectAward))!.Type);
        Assert.Equal(new DateTime(2026, 3, 1), d.RecognizedAt);
    }

    [Fact]
    public void Draft_falls_back_to_budget_and_skips_unselected_or_without_basis()
    {
        Assert.Equal(900_000, Savings.Draft(View(0, 800_000, budget: 900_000))!.Baseline);
        Assert.Null(Savings.Draft(View(1_000_000, 0)));
        Assert.Null(Savings.Draft(View(1_000_000, 900_000, selected: false)));
        Assert.Null(Savings.Draft(View(0, 900_000)));            // không dự toán, không giá gói
        var c = View(1_000_000, 900_000); c.Contract = new Contract { SignedDate = new DateTime(2026, 5, 10) };
        Assert.Equal(new DateTime(2026, 5, 10), Savings.Draft(c)!.RecognizedAt);   // ưu tiên ngày ký hợp đồng
    }

    [Fact]
    public void Totals_separate_overrun_from_savings_and_count_only_confirmed_as_validated()
    {
        var e = new[]
        {
            new SavingsEntry { Baseline = 1_000, NewAmount = 900, Status = SavingsStatus.Identified },                       // +100 ghi nhận
            new SavingsEntry { Baseline = 2_000, NewAmount = 1_700, Status = SavingsStatus.Validated },                      // +300 xác nhận
            new SavingsEntry { Baseline = 3_000, NewAmount = 2_500, Status = SavingsStatus.Realized, Realized = 450 },       // +500 thực hiện 450
            new SavingsEntry { Baseline = 1_000, NewAmount = 1_200, Status = SavingsStatus.Validated },                      // −200 vượt cơ sở
            new SavingsEntry { Baseline = 5_000, NewAmount = 1_000, Status = SavingsStatus.Rejected },                       // loại bỏ: không tính
        };
        var t = Savings.Totals(e);
        Assert.Equal(4, t.Count); Assert.Equal(7_000, t.Baseline);
        Assert.Equal(900, t.Identified);        // 100 + 300 + 500 (không trừ phần vượt)
        Assert.Equal(800, t.Validated);         // 300 + 500
        Assert.Equal(450, t.Realized); Assert.Equal(200, t.Overrun);
    }

    [Fact]
    public void Realized_is_like_for_like_on_executed_quantities()
    {
        var e = new SavingsEntry { Baseline = 1_000_000, NewAmount = 900_000 };
        // mới thực hiện 40% khối lượng: dự toán phần đó 400k, chi thực 350k → thực hiện 50k (không phải 100k)
        Assert.Equal(50_000, Savings.RealizedOf(e, View(1_000_000, 900_000, estForActual: 400_000, actual: 350_000)));
        Assert.Equal(100_000, Savings.RealizedOf(e, View(1_000_000, 900_000)));       // chưa có số thực tế: dùng cơ sở − giá chọn
    }

    [Fact]
    public void Target_lookup_and_closed_detection()
    {
        var s = new SavingsSettings { AnnualTargets = { [2026] = 5_000_000 } };
        Assert.Equal(5_000_000, Savings.TargetFor(s, 2026)); Assert.Equal(0, Savings.TargetFor(s, 2025));
        var v = View(1, 1); Assert.False(Savings.IsClosed(v));
        v.Package.Status = PackageStatus.Completed; Assert.True(Savings.IsClosed(v));
        v.Package.Status = PackageStatus.Executing; v.Contract = new Contract { Status = ContractStatus.Liquidated }; Assert.True(Savings.IsClosed(v));
    }
}
