using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>
/// Sổ khai báo quan hệ lợi ích giữa nhân sự và nhà cung cấp. Mọi người dùng tự khai báo cho mình; chỉ Quản trị / Giám đốc xem toàn bộ,
/// khai báo hộ và chấm dứt hiệu lực (để người có lợi ích không tự gỡ khai báo nhằm vượt kiểm soát).
/// </summary>
[Authorize]
public class ConflictInterestsController : ProcControllerBase
{
    public ConflictInterestsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    private bool Manager => User.IsAdmin() || User.IsInRole(AppRoles.Director);

    public async Task<IActionResult> Index(bool all = false)
    {
        var showAll = Manager && all;
        var q = Db.ConflictInterests.AsNoTracking().Include(c => c.User).Include(c => c.Vendor).Include(c => c.EndedBy).AsQueryable();
        if (!showAll) q = q.Where(c => c.UserId == Me);
        ViewBag.All = showAll; ViewBag.Manager = Manager;
        ViewData["Title"] = "Khai báo quan hệ lợi ích";
        return View(await q.OrderByDescending(c => c.IsActive).ThenByDescending(c => c.DeclaredAt).Take(500).ToListAsync());
    }

    public async Task<IActionResult> Create()
    {
        await LoadLists();
        ViewData["Title"] = "Khai báo quan hệ lợi ích";
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(int vendorId, ConflictRelation relation, string? description, int? userId)
    {
        var target = Manager && userId.HasValue ? userId.Value : Me;
        if (!await Db.Vendors.AnyAsync(v => v.Id == vendorId)) { TempData["Error"] = I18n.T("Chọn nhà cung cấp."); return RedirectToAction(nameof(Create)); }
        if (string.IsNullOrWhiteSpace(description) || description.Trim().Length < 5) { TempData["Error"] = I18n.T("Mô tả quan hệ (ít nhất 5 ký tự)."); return RedirectToAction(nameof(Create)); }
        var c = await ConflictRules.DeclareAsync(Db, target, vendorId, relation, description, target == Me ? "Tự khai báo" : "Khai báo hộ", Me);
        await Db.SaveChangesAsync();
        // Chứng từ chờ xử lý của NCC này mà người khai báo đang giữ → báo Giám đốc để phân công lại
        var directors = await Db.Users.Where(u => u.IsActive && u.Role == AppRoles.Director && u.Id != Me).Select(u => u.Id).ToListAsync();
        var v = await Db.Vendors.AsNoTracking().FirstAsync(x => x.Id == vendorId);
        var who = await Db.Users.AsNoTracking().Where(u => u.Id == target).Select(u => u.FullName).FirstAsync();
        foreach (var d in directors)
            Db.Notifications.Add(new Notification { UserId = d, Kind = NotificationKind.Warning, Title = $"Khai báo lợi ích: {who} – {v.Name}", Message = c.Relation.GetDisplayName() + ": " + c.Description, Url = "/ConflictInterests?all=true", CreatedAt = DateTime.Now });
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã ghi nhận khai báo. Từ nay không xử lý được chứng từ của nhà cung cấp này.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> End(int id, string? note)
    {
        if (!Manager) return Forbid();
        var c = await Db.ConflictInterests.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (c.UserId == Me && !User.IsAdmin()) { TempData["Error"] = I18n.T("Không tự chấm dứt khai báo của chính mình – nhờ người khác."); return RedirectToAction(nameof(Index), new { all = true }); }
        if (string.IsNullOrWhiteSpace(note)) { TempData["Error"] = I18n.T("Nhập lý do chấm dứt khai báo."); return RedirectToAction(nameof(Index), new { all = true }); }
        c.IsActive = false; c.EndedAt = DateTime.Now; c.EndedById = Me; c.EndedNote = note.Trim()[..Math.Min(500, note.Trim().Length)];
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã chấm dứt hiệu lực khai báo.");
        return RedirectToAction(nameof(Index), new { all = true });
    }

    private async Task LoadLists()
    {
        ViewBag.Vendors = await Db.Vendors.AsNoTracking().OrderBy(v => v.Name).Select(v => new { v.Id, v.Code, v.Name }).ToListAsync();
        ViewBag.Users = Manager ? await Db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName }).ToListAsync() : null;
    }
}
