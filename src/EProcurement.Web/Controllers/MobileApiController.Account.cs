using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public record MobileCode(string? Code);
public record MobileDisable2fa(string? Password, string? Code);

/// <summary>Thiết bị đăng nhập, xác thực hai lớp và tệp đính kèm cho ứng dụng điện thoại</summary>
public partial class MobileApiController
{
    private int CurrentSessionId => int.Parse(User.FindFirst(MobileAuthHandler.SessionClaim)!.Value);

    // ------------------------------------------------------------------ thiết bị đăng nhập
    [HttpGet("sessions")]
    public async Task<IActionResult> Sessions()
    {
        var now = DateTime.Now;
        var list = await _db.MobileSessions.AsNoTracking().Where(s => s.UserId == Me && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderByDescending(s => s.LastUsedAt).Select(s => new { s.Id, s.Device, s.CreatedAt, s.LastUsedAt }).ToListAsync();
        return Ok(list.Select(s => new { s.Id, device = s.Device ?? "Thiết bị không tên", created = s.CreatedAt, lastUsed = s.LastUsedAt, current = s.Id == CurrentSessionId }));
    }

    /// <summary>Thu hồi một thiết bị của chính mình; thu hồi chính phiên đang dùng = đăng xuất</summary>
    [HttpPost("sessions/{id:int}/revoke")]
    public async Task<IActionResult> RevokeSession(int id)
    {
        var s = await _db.MobileSessions.FirstOrDefaultAsync(x => x.Id == id && x.UserId == Me);
        if (s == null) return NotFound(new { error = I18n.T("Không tìm thấy thiết bị.") });
        s.RevokedAt ??= DateTime.Now;
        await _db.SaveChangesAsync();
        return Ok(new { current = id == CurrentSessionId });
    }

    // ------------------------------------------------------------------ xác thực hai lớp
    private async Task<(AppUser User, SecuritySettings Policy)> TwoFactorContextAsync() =>
        (await _db.Users.FirstAsync(u => u.Id == Me), await _store.GetAsync(SettingsStore.Security, () => new SecuritySettings()));

    [HttpGet("auth/2fa")]
    public async Task<IActionResult> TwoFactorStatus()
    {
        var (u, policy) = await TwoFactorContextAsync();
        return Ok(new { enabled = u.TwoFactorEnabled, required = policy.Requires(u.Role), recoveryLeft = TwoFactorService.RecoveryLeft(u) });
    }

    /// <summary>Tạo khóa mới (hoặc lấy lại khóa đang cài dở). Người dùng nhập khóa vào ứng dụng xác thực rồi xác nhận bằng mã 6 số</summary>
    [HttpPost("auth/2fa/start")]
    public async Task<IActionResult> StartTwoFactor()
    {
        var (u, policy) = await TwoFactorContextAsync();
        if (u.TwoFactorEnabled) return Fail(409, "Xác thực hai lớp đã được bật.");
        var secret = Service<TwoFactorService>().UnprotectSecret(u.TwoFactorSecret);
        if (secret == null) { secret = Totp.NewSecret(); u.TwoFactorSecret = Service<TwoFactorService>().ProtectSecret(secret); await _db.SaveChangesAsync(); }
        return Ok(new { secret, uri = Totp.OtpAuthUri(policy.TwoFactorIssuer, u.Username, secret), issuer = policy.TwoFactorIssuer, account = u.Username });
    }

    [HttpPost("auth/2fa/confirm")]
    public async Task<IActionResult> ConfirmTwoFactor(MobileCode m)
    {
        var (u, _) = await TwoFactorContextAsync();
        var secret = Service<TwoFactorService>().UnprotectSecret(u.TwoFactorSecret);
        if (u.TwoFactorEnabled || secret == null) return Fail(409, "Chưa có khóa đang cài đặt – bắt đầu lại.");
        if (!Totp.Verify(secret, m.Code, DateTimeOffset.UtcNow, null, out var step))
            return Fail(400, "Mã không đúng – kiểm tra giờ trên điện thoại và nhập mã đang hiển thị.");
        var codes = TwoFactorService.NewRecoveryCodes();
        u.TwoFactorEnabled = true; u.TwoFactorEnabledAt = DateTime.Now; u.TwoFactorLastStep = step; u.TwoFactorRecovery = TwoFactorService.SerializeHashes(codes);
        // phiên đang dùng vừa chứng minh được mã nên được coi là đã qua bước hai; các phiên khác phải đăng nhập lại kèm mã
        var current = await _db.MobileSessions.FirstAsync(s => s.Id == CurrentSessionId);
        current.Mfa = true;
        await _db.SaveChangesAsync();
        UserLifecycle.InvalidateSession(Service<Microsoft.Extensions.Caching.Memory.IMemoryCache>(), u.Id);
        return Ok(new { recoveryCodes = codes });
    }

    [HttpPost("auth/2fa/disable")]
    public async Task<IActionResult> DisableTwoFactor(MobileDisable2fa m)
    {
        var (u, policy) = await TwoFactorContextAsync();
        if (!u.TwoFactorEnabled) return Fail(409, "Xác thực hai lớp chưa được bật.");
        if (policy.Requires(u.Role)) return Fail(403, "Vai trò của bạn bắt buộc xác thực hai lớp – không thể tắt.");
        var secret = Service<TwoFactorService>().UnprotectSecret(u.TwoFactorSecret);
        var passOk = !string.IsNullOrEmpty(m.Password) && _hasher.VerifyHashedPassword(u, u.PasswordHash, m.Password) != PasswordVerificationResult.Failed;
        var codeOk = (secret != null && Totp.Verify(secret, m.Code, DateTimeOffset.UtcNow, u.TwoFactorLastStep, out _)) || TwoFactorService.ConsumeRecovery(u, m.Code);
        if (!passOk || !codeOk)
        {
            // sai mật khẩu / mã tính như đăng nhập sai để không dò được mã
            int f = u.FailedLogins; DateTime? until = u.LockoutEnd;
            var locked = LoginGuard.Fail(ref f, ref until);
            u.FailedLogins = f; u.LockoutEnd = until; await _db.SaveChangesAsync();
            return Fail(400, locked ? LoginGuard.LockedMessage(until!.Value) : "Mật khẩu hoặc mã xác thực không đúng.");
        }
        TwoFactorService.Reset(u);
        await _db.SaveChangesAsync();
        return Ok(new { });
    }

    // ------------------------------------------------------------------ tệp đính kèm (xem / tải, đúng quyền như web)
    private static readonly Dictionary<string, DocType> AttachmentTypes = new()
    {
        ["pr"] = DocType.PR, ["po"] = DocType.PO, ["rfq"] = DocType.RFQ, ["da"] = DocType.DirectAward, ["tender-plan"] = DocType.Tender,
        ["tender-result"] = DocType.Tender, ["selection-plan"] = DocType.SelectionPlan, ["prequalification"] = DocType.Prequalification, ["price-list"] = DocType.StandardPriceList
    };

    [HttpGet("attachments")]
    public async Task<IActionResult> Attachments(string type, int id)
    {
        if (!AttachmentTypes.TryGetValue(type, out var docType)) return BadRequest(new { error = I18n.T("Loại hồ sơ không hợp lệ.") });
        if (!await AttachmentRules.CanReadAsync(_db, User, docType, id)) return Ok(Array.Empty<object>());
        var list = await _db.Attachments.AsNoTracking().Where(a => a.DocumentType == docType && a.DocumentId == id).OrderBy(a => a.UploadedAt)
            .Select(a => new { a.Id, name = a.FileName, a.Size, a.ContentType, a.Note, uploaded = a.UploadedAt }).ToListAsync();
        return Ok(list);
    }

    [HttpGet("attachments/{id:int}/download")]
    public async Task<IActionResult> DownloadAttachment(int id)
    {
        var info = await _db.Attachments.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.DocumentType, x.DocumentId }).FirstOrDefaultAsync();
        if (info == null) return NotFound(new { error = I18n.T("Không tìm thấy tệp.") });
        if (!await AttachmentRules.CanReadAsync(_db, User, info.DocumentType, info.DocumentId)) return Forbid(MobileAuthHandler.SchemeName);
        var a = await _db.Attachments.AsNoTracking().FirstAsync(x => x.Id == id);
        return File(a.Data, a.ContentType, a.FileName);
    }
}
