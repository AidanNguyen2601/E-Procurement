using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Lỗi do ứng dụng điện thoại tự gửi về (không qua dịch vụ ngoài) – chỉ Quản trị xem</summary>
[Authorize(Roles = AppRoles.Admin)]
public class MobileReportsController : Controller
{
    private readonly EProcDbContext _db;
    public MobileReportsController(EProcDbContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        var since = DateTime.Now.AddDays(-30);
        ViewBag.Total = await _db.MobileErrorReports.CountAsync(x => x.CreatedAt > since);
        var rows = await _db.MobileErrorReports.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(200).ToListAsync();
        ViewBag.Users = await _db.Users.AsNoTracking().Where(u => rows.Select(r => r.UserId).Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName);
        return View(rows);
    }

    /// <summary>Xóa báo cáo cũ hơn 30 ngày (hoặc tất cả)</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Clear(bool all)
    {
        var cutoff = all ? DateTime.MaxValue : DateTime.Now.AddDays(-30);
        var n = await _db.MobileErrorReports.Where(x => x.CreatedAt < cutoff).ExecuteDeleteAsync();
        TempData["Success"] = I18n.T("Đã xóa {0} báo cáo.", n);
        return RedirectToAction(nameof(Index));
    }
}
