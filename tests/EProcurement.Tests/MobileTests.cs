using System.Security.Claims;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Xunit;

namespace EProcurement.Tests;

/// <summary>Phiên của ứng dụng điện thoại và quy tắc duyệt dùng chung web / điện thoại.</summary>
public class MobileTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 10, 0, 0);
    private static MobileSession Session() => new() { UserId = 1, CreatedAt = Now.AddDays(-1), LastUsedAt = Now.AddHours(-1), ExpiresAt = Now.AddDays(29) };
    private static AppUser User() => new() { Id = 1, IsActive = true, Role = AppRoles.Approver, CreatedAt = Now.AddDays(-10), PasswordChangedAt = Now.AddDays(-5) };

    [Fact]
    public void Valid_session_is_accepted() => Assert.Null(MobileSessions.Rejection(Session(), User(), new SecuritySettings(), Now));

    [Fact]
    public void Session_ends_when_revoked_expired_idle_or_account_changes()
    {
        string? Check(Action<MobileSession>? s = null, Action<AppUser>? u = null)
        {
            var session = Session(); var user = User();
            s?.Invoke(session); u?.Invoke(user);
            return MobileSessions.Rejection(session, user, new SecuritySettings(), Now);
        }
        Assert.NotNull(Check(s => s.RevokedAt = Now));
        Assert.NotNull(Check(s => s.ExpiresAt = Now));
        Assert.NotNull(Check(s => s.LastUsedAt = Now.AddDays(-8)));
        Assert.NotNull(Check(u: u => u.IsActive = false));
        Assert.NotNull(Check(u: u => u.PasswordChangedAt = Now));
        Assert.NotNull(Check(u: u => u.MustChangePassword = true));
        Assert.NotNull(Check(u: u => u.TwoFactorEnabled = true));                       // bật 2FA sau khi đăng nhập
        Assert.Null(Check(s => s.Mfa = true, u => u.TwoFactorEnabled = true));
        Assert.NotNull(MobileSessions.Rejection(Session(), null, new SecuritySettings(), Now));
    }

    [Fact]
    public void Tokens_are_random_and_only_the_hash_is_comparable()
    {
        var a = MobileSessions.NewToken();
        Assert.NotEqual(a, MobileSessions.NewToken());
        Assert.True(a.Length >= 40);
        Assert.Equal(64, MobileSessions.Hash(a).Length);
        Assert.DoesNotContain(a, MobileSessions.Hash(a));
    }

    private static ClaimsPrincipal As(int id, string role, string dept = "CNTT") => new(new ClaimsIdentity(new[]
    {
        new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Role, role), new Claim(ClaimsExtensions.DepartmentClaim, dept)
    }, "test"));

    private static PurchaseRequest Pr(PrStatus status, int requester = 9, string dept = "CNTT") => new() { Status = status, RequesterId = requester, Department = dept };

    [Fact]
    public void Who_may_decide_a_requisition()
    {
        Assert.True(ApprovalRules.CanDecide(Pr(PrStatus.Submitted), As(1, AppRoles.Approver)));
        Assert.False(ApprovalRules.CanDecide(Pr(PrStatus.Submitted), As(1, AppRoles.Approver, "Kế toán")));
        Assert.False(ApprovalRules.CanDecide(Pr(PrStatus.Submitted, requester: 1), As(1, AppRoles.Approver)));   // không tự duyệt
        Assert.False(ApprovalRules.CanDecide(Pr(PrStatus.Submitted), As(1, AppRoles.Director)));
        Assert.True(ApprovalRules.CanDecide(Pr(PrStatus.PendingDirector), As(1, AppRoles.Director)));
        Assert.False(ApprovalRules.CanDecide(Pr(PrStatus.Approved), As(1, AppRoles.Admin)));
        Assert.False(ApprovalRules.CanDecide(Pr(PrStatus.Submitted), As(1, AppRoles.Requester)));
    }

    [Fact]
    public void Pending_list_matches_the_decide_rule()
    {
        var all = new[] { Pr(PrStatus.Submitted), Pr(PrStatus.Submitted, requester: 1), Pr(PrStatus.Submitted, dept: "Kế toán"), Pr(PrStatus.PendingDirector), Pr(PrStatus.Draft) };
        foreach (var user in new[] { As(1, AppRoles.Approver), As(1, AppRoles.Director), As(1, AppRoles.Admin) })
            Assert.Equal(all.Where(p => ApprovalRules.CanDecide(p, user)), ApprovalRules.PendingRequests(all.AsQueryable(), user));
    }
}
