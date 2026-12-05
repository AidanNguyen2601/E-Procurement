using EProcurement.Web.Models.Entities;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class ComplaintRulesTests
{
    private static readonly DateTime Today = new(2026, 6, 10);

    [Fact]
    public void Sla_DependsOnSeverity()
    {
        Assert.Equal(new DateTime(2026, 6, 13), ComplaintRules.DueDate(ComplaintSeverity.Critical, Today));
        Assert.Equal(new DateTime(2026, 6, 17), ComplaintRules.DueDate(ComplaintSeverity.Major, Today));
        Assert.Equal(new DateTime(2026, 6, 24), ComplaintRules.DueDate(ComplaintSeverity.Minor, Today));
    }

    [Fact]
    public void Overdue_OnlyWhileWaitingForVendor()
    {
        var due = Today.AddDays(-1);
        Assert.True(ComplaintRules.IsOverdue(ComplaintStatus.Sent, due, Today));
        Assert.False(ComplaintRules.IsOverdue(ComplaintStatus.Sent, Today, Today));
        Assert.False(ComplaintRules.IsOverdue(ComplaintStatus.Responded, due, Today));
        Assert.False(ComplaintRules.IsOverdue(ComplaintStatus.Open, null, Today));
    }

    [Fact]
    public void ValidateNew_RequiresTextAndWarrantyInPeriod()
    {
        Assert.Null(ComplaintRules.ValidateNew("Hàng lỗi", "Vỏ móp", ComplaintType.Quality, null, Today));
        Assert.NotNull(ComplaintRules.ValidateNew(" ", "x", ComplaintType.Quality, null, Today));
        Assert.NotNull(ComplaintRules.ValidateNew("a", "", ComplaintType.Quality, null, Today));
        Assert.NotNull(ComplaintRules.ValidateNew("a", "b", ComplaintType.Warranty, null, Today));
        Assert.NotNull(ComplaintRules.ValidateNew("a", "b", ComplaintType.Warranty, Today.AddDays(-1), Today));
        Assert.Null(ComplaintRules.ValidateNew("a", "b", ComplaintType.Warranty, Today, Today));
    }

    [Fact]
    public void ValidateCapa_SeriousNeedsPreventiveAction()
    {
        Assert.Null(ComplaintRules.ValidateCapa(ComplaintSeverity.Minor, "gốc", "khắc phục", null, null, Today));
        Assert.NotNull(ComplaintRules.ValidateCapa(ComplaintSeverity.Major, "gốc", "khắc phục", null, null, Today));
        Assert.Null(ComplaintRules.ValidateCapa(ComplaintSeverity.Major, "gốc", "khắc phục", "phòng ngừa", Today, Today));
        Assert.NotNull(ComplaintRules.ValidateCapa(ComplaintSeverity.Minor, "", "k", null, null, Today));
        Assert.NotNull(ComplaintRules.ValidateCapa(ComplaintSeverity.Minor, "g", "", null, null, Today));
        Assert.NotNull(ComplaintRules.ValidateCapa(ComplaintSeverity.Minor, "g", "k", null, Today.AddDays(-1), Today));
    }

    [Fact]
    public void Warranty_EndAndState()
    {
        Assert.Null(ComplaintRules.WarrantyEnd(Today, null));
        Assert.Null(ComplaintRules.WarrantyEnd(Today, 0));
        var end = ComplaintRules.WarrantyEnd(new DateTime(2026, 1, 31), 12)!.Value;
        Assert.Equal(new DateTime(2027, 1, 31), end);
        Assert.Equal("expired", ComplaintRules.WarrantyState(Today.AddDays(-1), Today));
        Assert.Equal("soon", ComplaintRules.WarrantyState(Today.AddDays(30), Today));
        Assert.Equal("ok", ComplaintRules.WarrantyState(Today.AddDays(31), Today));
    }

    [Fact]
    public void RiskPoints_AreCapped() { Assert.Equal(0, ComplaintRules.RiskPoints(0, 0)); Assert.Equal(5, ComplaintRules.RiskPoints(1, 1)); Assert.Equal(10, ComplaintRules.RiskPoints(5, 5)); }
}

public class RoleHelperTests
{
    private static System.Security.Claims.ClaimsPrincipal P(string role) =>
        new(new System.Security.Claims.ClaimsIdentity(new[] { new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, role) }, "t"));

    [Fact]
    public void Composite_role_checks_use_helpers_not_comma_strings()
    {
        Assert.False(P(AppRoles.Accountant).IsInRole(AppRoles.Finance)); // IsInRole không hiểu chuỗi ghép – đây là lý do cần helper
        Assert.True(P(AppRoles.Accountant).IsFinance()); Assert.True(P(AppRoles.Admin).IsFinance()); Assert.False(P(AppRoles.Buyer).IsFinance());
        Assert.True(P(AppRoles.Buyer).IsPurchasing()); Assert.False(P(AppRoles.Accountant).IsPurchasing());
    }
}
