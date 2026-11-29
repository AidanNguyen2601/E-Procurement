using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Đăng nhập một lần (OpenID Connect): chuyển sang nhà cung cấp danh tính, nhận lại, khớp email với tài khoản trong hệ thống</summary>
public partial class AccountController
{
    private SsoOptions Sso => HttpContext.RequestServices.GetRequiredService<IOptions<SsoOptions>>().Value;

    [AllowAnonymous, HttpGet]
    public IActionResult SsoLogin(string? returnUrl = null)
    {
        if (!Sso.Enabled) return NotFound();
        return Challenge(new AuthenticationProperties { RedirectUri = Url.Action(nameof(SsoCallback), new { returnUrl }) }, "Sso");
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> SsoCallback(string? returnUrl = null)
    {
        var opts = Sso;
        if (!opts.Enabled) return NotFound();
        var ext = await HttpContext.AuthenticateAsync("External");
        await HttpContext.SignOutAsync("External");
        IActionResult Fail(string msg) { TempData["Error"] = msg; return RedirectToAction(nameof(Login)); }
        if (!ext.Succeeded || ext.Principal == null) return Fail(I18n.T("Đăng nhập SSO không thành công hoặc đã hết hạn – thử lại."));
        var users = await _db.Users.ToListAsync();
        var res = SsoMapper.Resolve(ext.Principal.Claims, opts, users);
        if (res.User == null) return Fail(res.Error ?? I18n.T("Không đăng nhập được."));
        var user = res.User;
        if (LoginGuard.IsLocked(user.LockoutEnd)) return Fail(LoginGuard.LockedMessage(user.LockoutEnd!.Value));
        if (res.Provisioned)
        {
            // tài khoản chỉ dùng SSO: mật khẩu ngẫu nhiên không ai biết (hash hợp lệ để đăng nhập mật khẩu bị từ chối thay vì lỗi)
            user.PasswordHash = _hasher.HashPassword(user, Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
            _db.Users.Add(user);
        }
        user.LastLoginAt = DateTime.Now;
        await _db.SaveChangesAsync();
        await SignInAsync(user, false, mfaSatisfied: opts.TrustIdpMfa);
        return LocalOrHome(returnUrl);
    }
}
