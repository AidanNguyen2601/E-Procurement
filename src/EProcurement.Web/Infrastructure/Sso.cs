using System.Security.Claims;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Đăng nhập một lần (OpenID Connect – Azure AD / Entra ID, Google Workspace, Keycloak…). Mặc định tắt.</summary>
public class SsoOptions
{
    public bool Enabled { get; set; }
    /// <summary>Ví dụ Azure AD: https://login.microsoftonline.com/{tenant-id}/v2.0 · Google: https://accounts.google.com</summary>
    public string Authority { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string ButtonText { get; set; } = "Đăng nhập bằng tài khoản công ty (SSO)";
    /// <summary>Claim chứa email để khớp người dùng; nếu thiếu thử preferred_username, upn</summary>
    public string EmailClaim { get; set; } = "email";
    /// <summary>false: ẩn form mật khẩu (chỉ Quản trị còn đăng nhập mật khẩu được – lối thoát khi SSO sự cố)</summary>
    public bool AllowLocalLogin { get; set; } = true;
    /// <summary>true: coi MFA của nhà cung cấp danh tính là đủ, không hỏi 2FA nội bộ / không ép bật 2FA</summary>
    public bool TrustIdpMfa { get; set; } = true;
    /// <summary>true: bắt buộc nhà cung cấp trả claim email_verified = true (Google có; Azure AD mặc định không có – khi đó dùng AllowedDomains)</summary>
    public bool RequireVerifiedEmail { get; set; }
    /// <summary>true: email lạ được tạo tài khoản với vai trò DefaultRole (không bao giờ là Quản trị / Giám đốc)</summary>
    public bool AutoProvision { get; set; }
    public string DefaultRole { get; set; } = AppRoles.Requester;
    public string DefaultDepartment { get; set; } = "";
    /// <summary>Chỉ nhận email thuộc các tên miền này (rỗng = mọi tên miền do nhà cung cấp danh tính xác thực)</summary>
    public List<string> AllowedDomains { get; set; } = new();
}

public record SsoResult(AppUser? User, string? Error, bool Provisioned = false);

public static class SsoMapper
{
    public static string? EmailOf(IEnumerable<Claim> claims, SsoOptions o)
    {
        var list = claims.ToList();
        foreach (var t in new[] { o.EmailClaim, "email", "preferred_username", "upn", ClaimTypes.Email })
        {
            var v = list.FirstOrDefault(c => c.Type.Equals(t, StringComparison.OrdinalIgnoreCase))?.Value;
            if (!string.IsNullOrWhiteSpace(v) && v.Contains('@')) return v.Trim();
        }
        return null;
    }

    /// <summary>Ánh xạ danh tính từ nhà cung cấp sang tài khoản trong hệ thống</summary>
    public static SsoResult Resolve(IEnumerable<Claim> claims, SsoOptions o, IEnumerable<AppUser> users)
    {
        var list = claims.ToList();
        var email = EmailOf(list, o);
        if (email == null) return new(null, I18n.T("Nhà cung cấp danh tính không trả về email – liên hệ quản trị."));
        // Có claim email_verified mà khác "true" (false, 0, rỗng…) → từ chối; thiếu claim chỉ bị từ chối khi bật RequireVerifiedEmail
        var ev = list.FirstOrDefault(c => c.Type.Equals("email_verified", StringComparison.OrdinalIgnoreCase));
        if (ev != null ? !ev.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) : o.RequireVerifiedEmail)
            return new(null, I18n.T("Email chưa được xác minh ở nhà cung cấp danh tính."));
        var domain = email[(email.LastIndexOf('@') + 1)..];
        if (o.AllowedDomains.Count > 0 && !o.AllowedDomains.Any(d => d.Trim().TrimStart('@').Equals(domain, StringComparison.OrdinalIgnoreCase)))
            return new(null, I18n.T("Tên miền email {0} không được phép đăng nhập.", domain));
        var matches = users.Where(u => u.Email != null && u.Email.Equals(email, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count > 1) return new(null, I18n.T("Email {0} trùng ở nhiều tài khoản – liên hệ quản trị.", email));
        if (matches.Count == 1)
        {
            var u = matches[0];
            if (!u.IsActive) return new(null, I18n.T("Tài khoản đã bị vô hiệu hóa."));
            return new(u, null);
        }
        if (!o.AutoProvision) return new(null, I18n.T("Email {0} chưa được cấp tài khoản trong hệ thống – liên hệ quản trị.", email));
        if (o.DefaultRole is AppRoles.Admin or AppRoles.Director || !AppRoles.All.Contains(o.DefaultRole)) return new(null, I18n.T("Cấu hình vai trò mặc định cho SSO không hợp lệ."));
        var name = list.FirstOrDefault(c => c.Type is "name" or ClaimTypes.Name)?.Value;
        var created = new AppUser
        {
            Username = email.Length > 50 ? email[..50] : email, FullName = string.IsNullOrWhiteSpace(name) ? email : name!, Email = email,
            Department = o.DefaultDepartment, Role = o.DefaultRole, PasswordHash = "!sso-only", IsActive = true
        };
        return new(created, null, true);
    }
}
