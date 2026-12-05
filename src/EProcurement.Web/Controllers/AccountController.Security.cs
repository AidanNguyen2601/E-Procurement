using System.Security.Claims;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Xác thực hai lớp (TOTP): nhập mã sau mật khẩu, bật / tắt, mã khôi phục</summary>
public partial class AccountController
{
    private async Task SignInAsync(AppUser user, bool remember, bool mfaSatisfied = false)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role),
            new(ClaimsExtensions.FullNameClaim, user.FullName),
            new(ClaimsExtensions.DepartmentClaim, user.Department)
        };
        if (user.TwoFactorEnabled || mfaSatisfied) claims.Add(new Claim(TwoFactorService.Claim, "1"));
        // Phiên đã qua 2FA không lưu qua lần đóng trình duyệt: cookie "ghi nhớ" gia hạn trượt sẽ giữ bước xác thực thứ hai vô thời hạn
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = remember && !(user.TwoFactorEnabled || mfaSatisfied) });
    }

    private IActionResult LocalOrHome(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction("Index", "Home");

    private async Task<SecuritySettings> PolicyAsync() => await HttpContext.RequestServices.GetRequiredService<SettingsStore>().GetAsync(SettingsStore.Security, () => new SecuritySettings());

    // ------------------------------------------------------------------ nhập mã sau mật khẩu
    [AllowAnonymous, HttpGet]
    public IActionResult TwoFactor()
    {
        if (_tf.ReadPending(Request.Cookies[TwoFactorService.PendingCookie]) == null) return RedirectToAction(nameof(Login));
        return View();
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TwoFactor(string? code)
    {
        var pend = _tf.ReadPending(Request.Cookies[TwoFactorService.PendingCookie]);
        if (pend == null) { TempData["Error"] = I18n.T("Phiên xác thực đã hết hạn – đăng nhập lại."); return RedirectToAction(nameof(Login)); }
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == pend.UserId);
        if (user == null || !user.IsActive || !user.TwoFactorEnabled || LoginGuard.IsLocked(user.LockoutEnd))
        {
            Response.Cookies.Delete(TwoFactorService.PendingCookie);
            TempData["Error"] = user != null && LoginGuard.IsLocked(user.LockoutEnd) ? LoginGuard.LockedMessage(user.LockoutEnd!.Value) : I18n.T("Không đăng nhập được.");
            return RedirectToAction(nameof(Login));
        }
        HttpContext.Items[AuditInterceptor.ActorKey] = (user.Id, user.Username);   // thay đổi ở bước này (mã khôi phục, khóa) ghi nhận đúng người
        var secret = _tf.UnprotectSecret(user.TwoFactorSecret);
        var ok = false;
        if (secret != null && Totp.Verify(secret, code, DateTimeOffset.UtcNow, user.TwoFactorLastStep, out var step)) { user.TwoFactorLastStep = step; ok = true; }
        else if (TwoFactorService.ConsumeRecovery(user, code)) ok = true;
        if (!ok)
        {
            int failed = user.FailedLogins; DateTime? until = user.LockoutEnd;
            var locked = LoginGuard.Fail(ref failed, ref until);
            user.FailedLogins = failed; user.LockoutEnd = until;
            await _db.SaveChangesAsync();
            if (locked) { Response.Cookies.Delete(TwoFactorService.PendingCookie); TempData["Error"] = LoginGuard.LockedMessage(until!.Value); return RedirectToAction(nameof(Login)); }
            ModelState.AddModelError(string.Empty, I18n.T("Mã xác thực không đúng hoặc đã hết hạn."));
            return View();
        }
        Response.Cookies.Delete(TwoFactorService.PendingCookie);
        user.FailedLogins = 0; user.LockoutEnd = null; user.LastLoginAt = DateTime.Now;
        await _db.SaveChangesAsync();
        await SignInAsync(user, pend.Remember);
        if (TwoFactorService.RecoveryLeft(user) <= 2) TempData["Error"] = I18n.T("Bạn còn {0} mã khôi phục – tạo bộ mã mới tại Bảo mật tài khoản.", TwoFactorService.RecoveryLeft(user));
        return LocalOrHome(pend.ReturnUrl);
    }

    // ------------------------------------------------------------------ bảo mật tài khoản
    private async Task<IActionResult> SecurityViewAsync(AppUser user, string? setupSecret = null, List<string>? recovery = null)
    {
        var policy = await PolicyAsync();
        ViewBag.Required = policy.Requires(user.Role);
        ViewBag.RecoveryLeft = TwoFactorService.RecoveryLeft(user);
        ViewBag.SetupSecret = setupSecret;
        ViewBag.Recovery = recovery;
        ViewBag.Issuer = policy.TwoFactorIssuer;
        if (setupSecret != null) ViewBag.OtpUri = Totp.OtpAuthUri(policy.TwoFactorIssuer, user.Username, setupSecret);
        ViewData["Title"] = "Bảo mật tài khoản";
        return View("Security", user);
    }

    [HttpGet]
    public async Task<IActionResult> Security(bool required = false)
    {
        var user = await _db.Users.FindAsync(User.GetUserId());
        if (user == null) return NotFound();
        if (required && !user.TwoFactorEnabled) TempData["Error"] = I18n.T("Vai trò của bạn bắt buộc bật xác thực hai lớp – bật tại đây để tiếp tục sử dụng hệ thống.");
        // đang dở dang cài đặt (đã tạo bí mật, chưa xác nhận): hiện lại khóa
        string? pending = !user.TwoFactorEnabled ? _tf.UnprotectSecret(user.TwoFactorSecret) : null;
        return await SecurityViewAsync(user, pending);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> StartTwoFactor()
    {
        var user = await _db.Users.FindAsync(User.GetUserId());
        if (user == null) return NotFound();
        if (user.TwoFactorEnabled) return RedirectToAction(nameof(Security));
        var secret = Totp.NewSecret();
        user.TwoFactorSecret = _tf.ProtectSecret(secret);
        await _db.SaveChangesAsync();
        return await SecurityViewAsync(user, secret);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmTwoFactor(string? code)
    {
        var user = await _db.Users.FindAsync(User.GetUserId());
        var secret = user == null ? null : _tf.UnprotectSecret(user.TwoFactorSecret);
        if (user == null || user.TwoFactorEnabled || secret == null) return RedirectToAction(nameof(Security));
        if (!Totp.Verify(secret, code, DateTimeOffset.UtcNow, null, out var step))
        {
            ModelState.AddModelError(string.Empty, I18n.T("Mã không đúng – kiểm tra giờ trên điện thoại và nhập mã đang hiển thị."));
            return await SecurityViewAsync(user, secret);
        }
        var codes = TwoFactorService.NewRecoveryCodes();
        user.TwoFactorEnabled = true; user.TwoFactorEnabledAt = DateTime.Now; user.TwoFactorLastStep = step; user.TwoFactorRecovery = TwoFactorService.SerializeHashes(codes);
        await _db.SaveChangesAsync();
        await SignInAsync(user, true);   // làm mới phiên: có dấu xác nhận 2FA
        return await SecurityViewAsync(user, null, codes);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelTwoFactorSetup()
    {
        var user = await _db.Users.FindAsync(User.GetUserId());
        if (user != null && !user.TwoFactorEnabled) { user.TwoFactorSecret = null; await _db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Security));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DisableTwoFactor(string? password, string? code)
    {
        var user = await _db.Users.FindAsync(User.GetUserId());
        if (user == null || !user.TwoFactorEnabled) return RedirectToAction(nameof(Security));
        if ((await PolicyAsync()).Requires(user.Role)) { TempData["Error"] = I18n.T("Vai trò của bạn bắt buộc xác thực hai lớp – không thể tắt."); return RedirectToAction(nameof(Security)); }
        var secret = _tf.UnprotectSecret(user.TwoFactorSecret);
        var passOk = !string.IsNullOrEmpty(password) && _hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
        var codeOk = (secret != null && Totp.Verify(secret, code, DateTimeOffset.UtcNow, user.TwoFactorLastStep, out _)) || TwoFactorService.ConsumeRecovery(user, code);
        if (!passOk || !codeOk) { TempData["Error"] = I18n.T("Mật khẩu hoặc mã xác thực không đúng."); return RedirectToAction(nameof(Security)); }
        TwoFactorService.Reset(user);
        await _db.SaveChangesAsync();
        await SignInAsync(user, true);
        TempData["Success"] = I18n.T("Đã tắt xác thực hai lớp.");
        return RedirectToAction(nameof(Security));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegenerateRecoveryCodes(string? code)
    {
        var user = await _db.Users.FindAsync(User.GetUserId());
        var secret = user == null ? null : _tf.UnprotectSecret(user.TwoFactorSecret);
        if (user == null || !user.TwoFactorEnabled || secret == null) return RedirectToAction(nameof(Security));
        if (!Totp.Verify(secret, code, DateTimeOffset.UtcNow, user.TwoFactorLastStep, out var step)) { TempData["Error"] = I18n.T("Mã xác thực không đúng."); return RedirectToAction(nameof(Security)); }
        var codes = TwoFactorService.NewRecoveryCodes();
        user.TwoFactorLastStep = step; user.TwoFactorRecovery = TwoFactorService.SerializeHashes(codes);
        await _db.SaveChangesAsync();
        return await SecurityViewAsync(user, null, codes);
    }
}
