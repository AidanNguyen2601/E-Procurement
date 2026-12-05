using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class CollabRulesTests
{
    private static readonly List<AppUser> Users = new()
    {
        new() { Id = 1, Username = "buyer", IsActive = true }, new() { Id = 2, Username = "ketoan.tt", IsActive = true },
        new() { Id = 3, Username = "nghi", IsActive = false }, new() { Id = 4, Username = "Director", IsActive = true }
    };

    [Fact]
    public void Mentions_match_active_users_case_insensitively_and_dedupe()
    {
        var m = CollabRules.Mentions("Nhờ @buyer và @ketoan.tt. xem giúp, @BUYER nhắc lại, @nghi, @khongco, mail a@buyer.vn", Users);
        Assert.Equal(new[] { 1, 2 }, m.Select(u => u.Id).OrderBy(x => x).ToArray());
        Assert.Equal(4, Assert.Single(CollabRules.Mentions("@director ơi", Users)).Id);
        Assert.Empty(CollabRules.Mentions("  ", Users));
    }

    [Fact]
    public void Comment_and_filter_validation()
    {
        Assert.NotNull(CollabRules.ValidateComment(" ")); Assert.Null(CollabRules.ValidateComment("ok")); Assert.NotNull(CollabRules.ValidateComment(new string('x', 1001)));
        Assert.Null(CollabRules.ValidateFilter("Của tôi", "?status=Approved", 0));
        Assert.NotNull(CollabRules.ValidateFilter("", "?a=1", 0));
        Assert.NotNull(CollabRules.ValidateFilter("x", "?", 0));
        Assert.NotNull(CollabRules.ValidateFilter("x", "http://evil.com/?a=1", 0));
        Assert.NotNull(CollabRules.ValidateFilter("x", "?returnUrl=https://evil.com", 0));
        Assert.NotNull(CollabRules.ValidateFilter("x", "?a=1", CollabRules.MaxFiltersPerArea));
    }
}

public class SlaRulesTests
{
    private static readonly DateTime T0 = new(2026, 6, 1, 8, 0, 0);

    [Fact]
    public void Step_strips_numbers_so_same_actions_group()
    {
        Assert.Equal("Gửi duyệt", SlaRules.Step("Gửi duyệt PR-2026-0007"));
        Assert.Equal("Đã chi đ", SlaRules.Step("Đã chi 1.234.000 đ"));
        Assert.Equal("(thao tác)", SlaRules.Step("123"));
    }

    [Fact]
    public void Steps_measure_gaps_between_consecutive_actions_and_sort_by_average()
    {
        var ev = new List<SlaEvent>
        {
            new(DocType.PR, 1, "Gửi duyệt", T0), new(DocType.PR, 1, "Trưởng bộ phận duyệt", T0.AddHours(2)), new(DocType.PR, 1, "Giám đốc duyệt", T0.AddHours(50)),
            new(DocType.PR, 2, "Gửi duyệt", T0), new(DocType.PR, 2, "Trưởng bộ phận duyệt", T0.AddHours(4)), new(DocType.PR, 2, "Giám đốc duyệt", T0.AddHours(100)),
        };
        var s = SlaRules.Steps(ev);
        Assert.Equal(2, s.Count);
        Assert.Equal("Trưởng bộ phận duyệt", s[0].From); Assert.Equal(72, s[0].AvgHours); Assert.Equal(96, s[0].MaxHours);
        Assert.Equal(3, s[1].AvgHours); Assert.Empty(SlaRules.Steps(ev, minCount: 3));
    }

    [Fact]
    public void Percentile_and_waiting_flags()
    {
        Assert.Equal(0, SlaRules.Percentile(new List<double>(), 0.9)); Assert.Equal(9, SlaRules.Percentile(Enumerable.Range(1, 10).Select(x => (double)x).ToList(), 0.9));
        var w = SlaRules.Waiting(new[] { (DocType.PR, 1, "A", "s", T0), (DocType.PO, 2, "B", "s", T0.AddHours(40)) }, T0.AddHours(50), 48);
        Assert.Equal("A", w[0].Label); Assert.True(w[0].Over); Assert.False(w[1].Over); Assert.Equal(10, w[1].Hours);
    }
}

public class ServiceEntryRulesTests
{
    private static ServiceLineInput L(decimal q = 1, decimal p = 100) => new("Bảo trì", q, p);

    [Fact]
    public void Validate_rules()
    {
        Assert.Null(ServiceEntryRules.Validate("T", DateTime.Today.AddDays(-30), DateTime.Today, new[] { L() }));
        Assert.NotNull(ServiceEntryRules.Validate(" ", DateTime.Today, DateTime.Today, new[] { L() }));
        Assert.NotNull(ServiceEntryRules.Validate("T", DateTime.Today, DateTime.Today.AddDays(-1), new[] { L() }));
        Assert.NotNull(ServiceEntryRules.Validate("T", DateTime.Today, DateTime.Today.AddDays(1), new[] { L() }));
        Assert.NotNull(ServiceEntryRules.Validate("T", DateTime.Today, DateTime.Today, new[] { new ServiceLineInput(" ", 1, 1) }));
        Assert.NotNull(ServiceEntryRules.Validate("T", DateTime.Today, DateTime.Today, new[] { L(0) }));
        Assert.NotNull(ServiceEntryRules.Validate("T", DateTime.Today, DateTime.Today, new[] { L(1, -1) }));
    }

    [Fact]
    public void Accepted_total_ceiling_decider_and_gate()
    {
        var lines = new[] { new ServiceEntryLine { Amount = 100, Accepted = true }, new ServiceEntryLine { Amount = 50, Accepted = false } };
        Assert.Equal(100, ServiceEntryRules.AcceptedTotal(lines));
        Assert.Null(ServiceEntryRules.ValidateCeiling(1000, 800, 200)); Assert.NotNull(ServiceEntryRules.ValidateCeiling(1000, 800, 201));
        Assert.False(ServiceEntryRules.CanDecide(5, 5, false)); Assert.True(ServiceEntryRules.CanDecide(5, 5, true)); Assert.True(ServiceEntryRules.CanDecide(5, 6, false));
        Assert.True(ServiceEntryRules.MilestoneBlocked(true, PaymentType.Milestone, false));
        Assert.False(ServiceEntryRules.MilestoneBlocked(true, PaymentType.Milestone, true));
        Assert.False(ServiceEntryRules.MilestoneBlocked(true, PaymentType.Advance, false));
        Assert.False(ServiceEntryRules.MilestoneBlocked(false, PaymentType.Milestone, false));
    }
}

public class WorkflowSettingsTests
{
    [Fact]
    public void FromConfigAndClamp()
    {
        var w = WorkflowSettings.From(new ProcurementSettings { RequireServiceEntryForMilestones = true, ApprovalSlaHours = 24 });
        Assert.True(w.RequireServiceEntryForMilestones); Assert.Equal(24, w.SlaHours);
        Assert.Equal(1, new WorkflowSettings { ApprovalSlaHours = 0 }.SlaHours);
        Assert.Equal(720, new WorkflowSettings { ApprovalSlaHours = 5000 }.SlaHours);
    }
}
