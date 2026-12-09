using System.Security.Cryptography;
using System.Text;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public record MobileSigningKey(string? Password);
public record MobileErrorBody(string? Version, string? Device, string? Message, string? Stack);

/// <summary>Khóa ký của thiết bị (để ký bằng vân tay/khuôn mặt), kiểm tra phiên bản và nhận báo lỗi từ ứng dụng</summary>
public partial class MobileApiController
{
    private static string KeyHash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();

    /// <summary>
    /// Cấp khóa ký cho thiết bị này sau khi nhập đúng mật khẩu một lần. Máy cất khóa sau lớp vân tay/khuôn mặt, nên về sau
    /// ký duyệt không phải gõ mật khẩu và mật khẩu không bao giờ nằm trên máy. Chỉ bản băm nằm ở máy chủ, gắn với phiên này.
    /// </summary>
    [HttpPost("auth/signing-key")]
    public async Task<IActionResult> IssueSigningKey(MobileSigningKey m)
    {
        if (await SignaturePassword.CheckAsync(_db, _hasher, Me, m.Password) is string bad) return Fail(400, bad);
        var key = MobileSessions.NewToken();
        var s = await _db.MobileSessions.FirstAsync(x => x.Id == CurrentSessionId);
        s.SignHash = KeyHash(key);
        await _db.SaveChangesAsync();
        return Ok(new { key });
    }

    [HttpPost("auth/signing-key/clear")]
    public async Task<IActionResult> ClearSigningKey()
    {
        var s = await _db.MobileSessions.FirstAsync(x => x.Id == CurrentSessionId);
        s.SignHash = null;
        await _db.SaveChangesAsync();
        return Ok(new { });
    }

    /// <summary>Khóa ký còn hiệu lực? (để ứng dụng biết có hiện nút vân tay không)</summary>
    private async Task<bool> SigningKeyValidAsync(string? key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        var hash = await _db.MobileSessions.AsNoTracking().Where(x => x.Id == CurrentSessionId).Select(x => x.SignHash).FirstOrDefaultAsync();
        return hash != null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(hash), Encoding.ASCII.GetBytes(KeyHash(key)));
    }

    /// <summary>Ký bằng khóa thiết bị (đã mở khóa bằng vân tay/khuôn mặt) hoặc mật khẩu; null = hợp lệ hoặc hệ thống không bắt buộc ký</summary>
    private async Task<IActionResult?> CheckSignatureAsync(MobileDecision m)
    {
        if (!string.IsNullOrEmpty(m.SignKey))
            return await SigningKeyValidAsync(m.SignKey) ? null : Fail(400, "Khóa ký của thiết bị không còn hiệu lực – nhập mật khẩu để ký.");
        if (_settings.RequireSignature && await SignaturePassword.CheckAsync(_db, _hasher, Me, m.Password) is string sign) return Fail(400, sign);
        return null;
    }

    /// <summary>Phiên bản tối thiểu / mới nhất của ứng dụng (cấu hình Mobile:MinVersion, Mobile:LatestVersion, Mobile:UpdateUrl)</summary>
    [AllowAnonymous]
    [HttpGet("version")]
    public IActionResult Version()
    {
        var cfg = Service<IConfiguration>();
        return Ok(new { min = cfg["Mobile:MinVersion"] ?? "0.0.0", latest = cfg["Mobile:LatestVersion"], url = cfg["Mobile:UpdateUrl"] });
    }

    [HttpPost("errors")]
    public async Task<IActionResult> ReportError(MobileErrorBody m)
    {
        if (string.IsNullOrWhiteSpace(m.Message)) return Ok(new { });
        // chặn ngập: tối đa 200 báo cáo mỗi giờ cho cả hệ thống
        var since = DateTime.Now.AddHours(-1);
        if (await _db.MobileErrorReports.CountAsync(x => x.CreatedAt > since) >= 200) return Ok(new { });
        static string? Cut(string? s, int n) => s == null ? null : s.Length > n ? s[..n] : s;
        _db.MobileErrorReports.Add(new MobileErrorReport { UserId = Me, AppVersion = Cut(m.Version, 30), Device = Cut(m.Device, 100), Message = Cut(m.Message, 500)!, Stack = Cut(m.Stack, 4000) });
        await _db.SaveChangesAsync();
        return Ok(new { });
    }
}
