using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class ContractLifecycleTests
{
    private static ClauseTemplate T(int id, string title, bool mandatory = false, ClauseRisk risk = ClauseRisk.Medium, string text = "Nội dung chuẩn") => new() { Id = id, Code = "C" + id, Title = title, Text = text, IsMandatory = mandatory, Risk = risk };

    [Fact]
    public void Check_reports_missing_mandatory_and_risky_deviations()
    {
        var lib = new[] { T(1, "Giá", true, ClauseRisk.High), T(2, "Bảo hành"), T(3, "Phạt", true, ClauseRisk.High), T(4, "Cũ", true) };
        lib[3].IsActive = false;      // ngừng dùng: không yêu cầu
        var clauses = new[] { new ContractClause { TemplateId = 1, Deviates = true }, new ContractClause { TemplateId = 2, Deviates = true }, new ContractClause { Title = "Riêng", Deviates = true } };
        var r = ContractLifecycle.Check(clauses, lib);
        Assert.Equal(new[] { "Phạt" }, r.MissingMandatory.Select(t => t.Title).ToArray());
        Assert.Equal(3, r.Deviations.Count);
        Assert.Single(r.HighRiskDeviations);                  // chỉ điều khoản "Giá" (rủi ro cao) bị sửa
    }

    [Fact]
    public void Differs_ignores_whitespace_only_changes()
    {
        var t = T(1, "x", text: "Bên mua  thanh toán\r\nsau 30 ngày.");
        Assert.False(ContractLifecycle.Differs("Bên mua thanh toán sau 30 ngày.", t));
        Assert.True(ContractLifecycle.Differs("Bên mua thanh toán sau 45 ngày.", t));
    }

    [Fact]
    public void Kpi_direction_summary_and_penalty()
    {
        var up = new ContractKpi { Target = 99, HigherIsBetter = true, PenaltyPercent = 1 };
        Assert.True(ContractLifecycle.Met(up, 99)); Assert.False(ContractLifecycle.Met(up, 98.9m));
        var down = new ContractKpi { Target = 4, HigherIsBetter = false, PenaltyPercent = 0.5m };
        Assert.True(ContractLifecycle.Met(down, 3.5m)); Assert.False(ContractLifecycle.Met(down, 4.1m));
        down.Readings.Add(new ContractKpiReading { Period = "2026-01", Value = 3 }); down.Readings.Add(new ContractKpiReading { Period = "2026-02", Value = 6 });
        down.Readings.Add(new ContractKpiReading { Period = "2026-03", Value = 9 });
        var s = ContractLifecycle.Summary(down, 1_000_000_000);
        Assert.Equal(3, s.Periods); Assert.Equal(2, s.Failed); Assert.Equal(10_000_000, s.Penalty);   // 1 tỷ × 0,5% × 2 kỳ
        Assert.False(s.LastMet);
        Assert.Equal(10_000_000, ContractLifecycle.SuggestedPenalty(new[] { down, up }, 1_000_000_000));
        Assert.Null(ContractLifecycle.Summary(up, 1).LastMet);
    }

    [Fact]
    public void Obligation_state_and_recurring_completion()
    {
        var today = new DateTime(2026, 6, 10);
        ContractObligation O(int dueOffset, ObligationStatus s = ObligationStatus.Open) => new() { DueDate = today.AddDays(dueOffset), Status = s, ContractId = 7, Title = "Báo cáo", RepeatMonths = 3 };
        Assert.Equal("Quá hạn", ContractLifecycle.ObligationState(O(-1), today));
        Assert.Equal("Sắp đến hạn", ContractLifecycle.ObligationState(O(7), today));
        Assert.Equal("Đang chờ", ContractLifecycle.ObligationState(O(8), today));
        Assert.Equal("Đã hoàn thành", ContractLifecycle.ObligationState(O(-30, ObligationStatus.Done), today));
        // hoàn thành đúng hạn → kỳ kế tiếp +3 tháng từ hạn cũ
        var o = O(0); var next = ContractLifecycle.Complete(o, today, "ok")!;
        Assert.Equal(ObligationStatus.Done, o.Status); Assert.Equal(today.AddMonths(3), next.DueDate); Assert.Equal(ObligationStatus.Open, next.Status); Assert.Equal(7, next.ContractId);
        // trễ nhiều kỳ → bỏ qua kỳ đã trôi, không tạo hạn trong quá khứ
        var late = O(-200); var n2 = ContractLifecycle.Complete(late, today, null)!;
        Assert.True(n2.DueDate > today);
        Assert.Null(ContractLifecycle.Complete(new ContractObligation { DueDate = today, RepeatMonths = 0 }, today, null));
    }

    [Fact]
    public void Renewal_state_depends_on_notice_days_and_decision()
    {
        var today = new DateTime(2026, 6, 1);
        var c = new Contract { Status = ContractStatus.Active, EndDate = new DateTime(2026, 8, 15), RenewalNoticeDays = 60 };   // phải quyết định từ 16/6
        var r = ContractLifecycle.Renewal(c, today);
        Assert.False(r.NeedsDecision); Assert.Equal(new DateTime(2026, 6, 16), r.NoticeDate); Assert.Equal(75, r.DaysLeft);
        Assert.True(ContractLifecycle.Renewal(c, new DateTime(2026, 6, 16)).NeedsDecision);
        Assert.Equal("Khẩn", ContractLifecycle.Renewal(c, new DateTime(2026, 7, 20)).Level);
        c.RenewalDecision = RenewalDecision.Renew;
        Assert.False(ContractLifecycle.Renewal(c, new DateTime(2026, 7, 20)).NeedsDecision);
        Assert.Equal("Đã hết hạn", ContractLifecycle.Renewal(c, new DateTime(2026, 9, 1)).Level);
    }
}
