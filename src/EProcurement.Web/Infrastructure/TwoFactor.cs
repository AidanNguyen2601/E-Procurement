using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.DataProtection;

namespace EProcurement.Web.Infrastructure;

/// <summary>Mật khẩu dùng một lần theo thời gian (TOTP, RFC 6238: HMAC-SHA1, 6 chữ số, bước 30 giây) – tương thích Google / Microsoft Authenticator, Authy…</summary>
public static class Totp
{
    public const int Step = 30, Digits = 6;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string NewSecret() => Base32(RandomNumberGenerator.GetBytes(20));

    public static string Base32(byte[] data)
    {
        var sb = new StringBuilder(); int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b; bits += 8;
            while (bits >= 5) { sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    public static byte[] FromBase32(string s)
    {
        var res = new List<byte>(); int buffer = 0, bits = 0;
        foreach (var ch in s.Trim().Replace(" ", "").Replace("-", "").TrimEnd('=').ToUpperInvariant())
        {
            var v = Alphabet.IndexOf(ch);
            if (v < 0) throw new FormatException("Ký tự không hợp lệ");
            buffer = (buffer << 5) | v; bits += 5;
            if (bits >= 8) { res.Add((byte)((buffer >> (bits - 8)) & 255)); bits -= 8; }
        }
        return res.ToArray();
    }

    public static long StepOf(DateTimeOffset at) => at.ToUnixTimeSeconds() / Step;

    public static string Code(string secret, long step)
    {
        var counter = BitConverter.GetBytes(step); if (BitConverter.IsLittleEndian) Array.Reverse(counter);
        using var h = new HMACSHA1(FromBase32(secret));
        var hash = h.ComputeHash(counter);
        var off = hash[^1] & 0x0F;
        var bin = ((hash[off] & 0x7F) << 24) | (hash[off + 1] << 16) | (hash[off + 2] << 8) | hash[off + 3];
        return (bin % (int)Math.Pow(10, Digits)).ToString().PadLeft(Digits, '0');
    }

    /// <summary>Kiểm tra mã trong cửa sổ ±<paramref name="window"/> bước; mã chỉ được dùng một lần (bước phải lớn hơn <paramref name="lastUsedStep"/>)</summary>
    public static bool Verify(string secret, string? input, DateTimeOffset now, long? lastUsedStep, out long matchedStep, int window = 1)
    {
        matchedStep = 0;
        var digits = new string((input ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length != Digits) return false;
        var cur = StepOf(now);
        for (var s = cur - window; s <= cur + window; s++)
        {
            if (lastUsedStep.HasValue && s <= lastUsedStep.Value) continue;
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Code(secret, s)), Encoding.ASCII.GetBytes(digits))) { matchedStep = s; return true; }
        }
        return false;
    }

    public static string OtpAuthUri(string issuer, string account, string secret) =>
        $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(account)}?secret={secret}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits={Digits}&period={Step}";
}

/// <summary>Chính sách bảo mật (Thiết lập › Bảo mật đăng nhập)</summary>
public class SecuritySettings
{
    /// <summary>Vai trò bắt buộc bật xác thực hai lớp (rỗng = không bắt buộc). Người chưa bật bị chuyển tới trang bảo mật.</summary>
    public List<string> RequireTwoFactorRoles { get; set; } = new();
    public string TwoFactorIssuer { get; set; } = "E-Procurement";
    /// <summary>Mật khẩu hết hạn sau ngần này ngày kể từ lần đổi gần nhất (0 = không hết hạn); 0–730</summary>
    public int PasswordMaxAgeDays { get; set; }
    /// <summary>Mật khẩu do quản trị đặt / đặt lại phải được người dùng đổi ngay ở lần đăng nhập tới</summary>
    public bool ForceChangeOnReset { get; set; } = true;

    public int MaxAge => Math.Clamp(PasswordMaxAgeDays, 0, 730);
    /// <summary>Phải đổi mật khẩu ngay: bị buộc, hoặc đã quá hạn theo chính sách</summary>
    public bool MustChange(bool forced, DateTime? changedAt, DateTime createdAt, DateTime now) => forced || (MaxAge > 0 && now.Date > (changedAt ?? createdAt).Date.AddDays(MaxAge));
    public bool Requires(string role) => RequireTwoFactorRoles.Contains(role, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Bí mật TOTP (mã hóa bằng Data Protection), mã khôi phục (băm), phiên chờ nhập mã (cookie ký, hết hạn 5 phút)</summary>
public class TwoFactorService
{
    public const string PendingCookie = ".EProc.2fa";
    public const string Claim = "eproc:2fa";
    private readonly IDataProtector _secrets;
    private readonly ITimeLimitedDataProtector _pending;

    public TwoFactorService(IDataProtectionProvider dp)
    {
        _secrets = dp.CreateProtector("EProc.TwoFactor.Secret");
        _pending = dp.CreateProtector("EProc.TwoFactor.Pending").ToTimeLimitedDataProtector();
    }

    public string ProtectSecret(string secret) => _secrets.Protect(secret);
    public string? UnprotectSecret(string? protectedSecret)
    {
        if (string.IsNullOrEmpty(protectedSecret)) return null;
        try { return _secrets.Unprotect(protectedSecret); } catch (CryptographicException) { return null; }
    }

    public record Pending(int UserId, bool Remember, string? ReturnUrl);
    public string ProtectPending(Pending p) => _pending.Protect(JsonSerializer.Serialize(p), TimeSpan.FromMinutes(5));
    public Pending? ReadPending(string? cookie)
    {
        if (string.IsNullOrEmpty(cookie)) return null;
        try { return JsonSerializer.Deserialize<Pending>(_pending.Unprotect(cookie)); } catch { return null; }
    }

    // ---- mã khôi phục: 10 mã dạng XXXXX-XXXXX (≈ 50 bit); lưu SHA-256 ----
    public static List<string> NewRecoveryCodes(int n = 10)
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        string Part() => new(Enumerable.Range(0, 5).Select(_ => chars[RandomNumberGenerator.GetInt32(chars.Length)]).ToArray());
        return Enumerable.Range(0, n).Select(_ => Part() + "-" + Part()).ToList();
    }

    static string Norm(string c) => new string(c.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
    public static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("eproc-recovery:" + Norm(code))));
    public static string SerializeHashes(IEnumerable<string> codes) => JsonSerializer.Serialize(codes.Select(Hash));

    /// <summary>Dùng một mã khôi phục: trả về true và loại mã khỏi danh sách nếu đúng</summary>
    public static bool ConsumeRecovery(AppUser u, string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || string.IsNullOrEmpty(u.TwoFactorRecovery) || Norm(input).Length != 10) return false;
        List<string> hashes;
        try { hashes = JsonSerializer.Deserialize<List<string>>(u.TwoFactorRecovery) ?? new(); } catch (JsonException) { return false; }
        var h = Hash(input);
        var hit = hashes.FirstOrDefault(x => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(x), Encoding.ASCII.GetBytes(h)));
        if (hit == null) return false;
        hashes.Remove(hit); u.TwoFactorRecovery = JsonSerializer.Serialize(hashes);
        return true;
    }

    public static int RecoveryLeft(AppUser u)
    {
        try { return string.IsNullOrEmpty(u.TwoFactorRecovery) ? 0 : JsonSerializer.Deserialize<List<string>>(u.TwoFactorRecovery)?.Count ?? 0; } catch (JsonException) { return 0; }
    }

    public static void Reset(AppUser u) { u.TwoFactorEnabled = false; u.TwoFactorSecret = null; u.TwoFactorRecovery = null; u.TwoFactorLastStep = null; u.TwoFactorEnabledAt = null; }
}

/// <summary>Người dùng thuộc vai trò bắt buộc 2FA mà chưa bật thì chỉ được vào trang bảo mật tài khoản (và đăng xuất)</summary>
public class TwoFactorEnforcementMiddleware
{
    private readonly RequestDelegate _next;
    public TwoFactorEnforcementMiddleware(RequestDelegate next) => _next = next;

    private static readonly string[] Allowed = { "/Account/Security", "/Account/Logout", "/Account/TwoFactor", "/lib/", "/css/", "/js/", "/health", "/Lang" };

    public async Task InvokeAsync(HttpContext ctx, SettingsStore store)
    {
        var u = ctx.User;
        if (u.Identity?.IsAuthenticated == true && u.FindFirst(TwoFactorService.Claim) == null)
        {
            var path = ctx.Request.Path.Value ?? "";
            if (!Allowed.Any(a => path.StartsWith(a, StringComparison.OrdinalIgnoreCase)))
            {
                var role = u.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "";
                var settings = await store.GetAsync(SettingsStore.Security, () => new SecuritySettings());
                if (settings.Requires(role))
                {
                    if (HttpMethods.IsGet(ctx.Request.Method)) { ctx.Response.Redirect("/Account/Security?required=1"); return; }
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return;
                }
            }
        }
        await _next(ctx);
    }
}
