using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc phiên của ứng dụng điện thoại</summary>
public static class MobileSessions
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);
    public static readonly TimeSpan IdleLimit = TimeSpan.FromDays(7);

    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Lý do phiên không còn dùng được (null = dùng được). Kiểm lại ở mỗi yêu cầu nên khóa tài khoản, đổi mật khẩu, đổi chính sách có hiệu lực ngay</summary>
    public static string? Rejection(MobileSession s, AppUser? u, SecuritySettings sec, DateTime now)
    {
        if (s.RevokedAt != null) return "Phiên đã đăng xuất.";
        if (now >= s.ExpiresAt || now - s.LastUsedAt > IdleLimit) return "Phiên đã hết hạn.";
        if (u == null || !u.IsActive) return "Tài khoản đã bị khóa.";
        if (u.PasswordChangedAt > s.CreatedAt) return "Mật khẩu đã đổi – đăng nhập lại.";
        if (sec.MustChange(u.MustChangePassword, u.PasswordChangedAt, u.CreatedAt, now)) return "Cần đổi mật khẩu trên web trước.";
        if (u.TwoFactorEnabled && !s.Mfa) return "Tài khoản vừa bật xác thực hai lớp – đăng nhập lại.";
        if (!u.TwoFactorEnabled && sec.Requires(u.Role)) return "Vai trò này bắt buộc xác thực hai lớp – bật trên web trước.";
        return null;
    }
}

/// <summary>Xác thực header "Authorization: Bearer …" cho /api/mobile. Claims giống phiên web để mọi quy tắc phân quyền dùng lại được</summary>
public class MobileAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "Mobile";
    public const string SessionClaim = "eproc:mobile-session";

    public MobileAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : base(o, l, e) { }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();
        var hash = MobileSessions.Hash(header[7..].Trim());

        var db = Context.RequestServices.GetRequiredService<EProcDbContext>();
        var session = await db.MobileSessions.FirstOrDefaultAsync(s => s.TokenHash == hash);
        if (session == null) return AuthenticateResult.Fail("Mã truy cập không hợp lệ.");
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == session.UserId);
        var sec = await Context.RequestServices.GetRequiredService<SettingsStore>().GetAsync(SettingsStore.Security, () => new SecuritySettings());
        var now = DateTime.Now;
        if (MobileSessions.Rejection(session, user, sec, now) is string why) return AuthenticateResult.Fail(why);

        if (now - session.LastUsedAt > TimeSpan.FromMinutes(5))
        {
            session.LastUsedAt = now;
            await db.SaveChangesAsync();
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user!.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role),
            new(ClaimsExtensions.FullNameClaim, user.FullName),
            new(ClaimsExtensions.DepartmentClaim, user.Department),
            new(SessionClaim, session.Id.ToString())
        };
        if (session.Mfa) claims.Add(new Claim(TwoFactorService.Claim, "1"));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var result = await HandleAuthenticateOnceSafeAsync();
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        await Response.WriteAsJsonAsync(new { error = result.Failure?.Message ?? "Chưa đăng nhập." });
    }

    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        await Response.WriteAsJsonAsync(new { error = "Bạn không có quyền thực hiện thao tác này." });
    }
}
