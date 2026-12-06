using System.Security.Claims;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public partial class AccountController : Controller
{
    private readonly EProcDbContext _db;
    private readonly IPasswordHasher<AppUser> _hasher;
    private readonly TwoFactorService _tf;

    public AccountController(EProcDbContext db, IPasswordHasher<AppUser> hasher, TwoFactorService tf)
    {
        _db = db;
        _hasher = hasher;
        _tf = tf;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Home");
        ViewBag.Sso = Sso;
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == vm.Username);
        ViewBag.Sso = Sso;
        if (Sso.Enabled && !Sso.AllowLocalLogin && (user == null || user.Role != AppRoles.Admin))
        {
            ModelState.AddModelError(string.Empty, I18n.T("Đăng nhập bằng mật khẩu đã tắt – dùng đăng nhập SSO."));
            return View(vm);
        }

        if (user != null && LoginGuard.IsLocked(user.LockoutEnd))
        {
            ModelState.AddModelError(string.Empty, LoginGuard.LockedMessage(user.LockoutEnd!.Value));
            return View(vm);
        }
        if (user == null || !user.IsActive ||
            _hasher.VerifyHashedPassword(user, user.PasswordHash, vm.Password) == PasswordVerificationResult.Failed)
        {
            if (user != null)
            {
                int failed = user.FailedLogins; DateTime? until = user.LockoutEnd;
                var locked = LoginGuard.Fail(ref failed, ref until);
                user.FailedLogins = failed; user.LockoutEnd = until;
                await _db.SaveChangesAsync();
                if (locked) { ModelState.AddModelError(string.Empty, LoginGuard.LockedMessage(until!.Value)); return View(vm); }
            }
            ModelState.AddModelError(string.Empty, I18n.T("Tên đăng nhập hoặc mật khẩu không đúng, hoặc tài khoản đã bị khóa."));
            return View(vm);
        }
        user.FailedLogins = 0; user.LockoutEnd = null;
        if (user.TwoFactorEnabled)
        {
            // Mật khẩu đúng nhưng chưa đăng nhập: chờ mã xác thực hai lớp (cookie ký, hết hạn sau 5 phút)
            await _db.SaveChangesAsync();
            Response.Cookies.Append(TwoFactorService.PendingCookie, _tf.ProtectPending(new TwoFactorService.Pending(user.Id, vm.RememberMe, vm.ReturnUrl)),
                new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps, MaxAge = TimeSpan.FromMinutes(5), IsEssential = true });
            return RedirectToAction(nameof(TwoFactor));
        }
        await SignInAsync(user, vm.RememberMe);
        user.LastLoginAt = DateTime.Now;
        await _db.SaveChangesAsync();
        return LocalOrHome(vm.ReturnUrl);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var user = await _db.Users.FindAsync(User.GetUserId());
        if (user == null) return NotFound();

        if (_hasher.VerifyHashedPassword(user, user.PasswordHash, vm.CurrentPassword) == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError(nameof(vm.CurrentPassword), I18n.T("Mật khẩu hiện tại không đúng"));
            return View(vm);
        }

        var weak = PasswordPolicy.Check(vm.NewPassword, user.Username, user.Email, vm.NewPassword == vm.CurrentPassword);
        if (weak.Count > 0) { foreach (var w in weak) ModelState.AddModelError(nameof(vm.NewPassword), I18n.T(w)); return View(vm); }

        user.PasswordHash = _hasher.HashPassword(user, vm.NewPassword);
        user.PasswordChangedAt = DateTime.Now; user.MustChangePassword = false;
        UserLifecycle.InvalidateSession(HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>(), user.Id);
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đổi mật khẩu thành công.");
        return RedirectToAction("Index", "Home");
    }

    [AllowAnonymous]
    public IActionResult AccessDenied() => View();
}
