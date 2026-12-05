using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public record CollabModel(DocType Type, int Id, List<DocComment> Comments, bool Watching, int Watchers);

/// <summary>Bình luận và @mention trên chứng từ, theo dõi chứng từ, bộ lọc lưu sẵn</summary>
[Authorize]
public class CollabController : Controller
{
    private readonly EProcDbContext _db;
    public CollabController(EProcDbContext db) => _db = db;
    private int Me => User.GetUserId();

    private IActionResult Back(string? returnUrl, DocType type, int id) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : LocalRedirect(Notifications_UrlOf(type, id));
    private static string Notifications_UrlOf(DocType t, int id) => NotificationService.UrlOf(t, id);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Comment(DocType type, int id, string? body, string? returnUrl)
    {
        if (!CollabRules.Commentable.Contains(type) || id <= 0) return BadRequest();
        if (CollabRules.ValidateComment(body) is string err) { TempData["Error"] = I18n.T(err); return Back(returnUrl, type, id); }
        var c = new DocComment { DocumentType = type, DocumentId = id, UserId = Me, Body = body!.Trim() };
        _db.DocComments.Add(c);
        var users = await _db.Users.AsNoTracking().Where(u => u.IsActive).ToListAsync();
        var me = users.FirstOrDefault(u => u.Id == Me)?.FullName ?? "";
        var url = NotificationService.UrlOf(type, id);
        var notified = new HashSet<int>();
        foreach (var u in CollabRules.Mentions(c.Body, users).Where(u => u.Id != Me))
            if (notified.Add(u.Id)) _db.Notifications.Add(new Notification { UserId = u.Id, Kind = NotificationKind.Action, Title = $"{me} nhắc bạn trong {type.GetDisplayName().ToLower()} #{id}", Message = c.Body.Length > 300 ? c.Body[..300] + "…" : c.Body, Url = url, DocumentType = type, DocumentId = id });
        // Người theo dõi chứng từ cũng được báo có bình luận mới
        foreach (var uid in await _db.DocWatches.Where(w => w.DocumentType == type && w.DocumentId == id && w.UserId != Me).Select(w => w.UserId).ToListAsync())
            if (notified.Add(uid)) _db.Notifications.Add(new Notification { UserId = uid, Kind = NotificationKind.Info, Title = $"{me} bình luận trong {type.GetDisplayName().ToLower()} #{id}", Message = c.Body.Length > 300 ? c.Body[..300] + "…" : c.Body, Url = url, DocumentType = type, DocumentId = id });
        await _db.SaveChangesAsync();
        return Back(returnUrl, type, id);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Watch(DocType type, int id, string? returnUrl)
    {
        if (!CollabRules.Commentable.Contains(type) || id <= 0) return BadRequest();
        var w = await _db.DocWatches.FirstOrDefaultAsync(x => x.UserId == Me && x.DocumentType == type && x.DocumentId == id);
        if (w == null) { _db.DocWatches.Add(new DocWatch { UserId = Me, DocumentType = type, DocumentId = id }); TempData["Success"] = I18n.T("Đã theo dõi chứng từ – bạn sẽ nhận thông báo khi có thao tác mới."); }
        else { _db.DocWatches.Remove(w); TempData["Success"] = I18n.T("Đã bỏ theo dõi."); }
        await _db.SaveChangesAsync();
        return Back(returnUrl, type, id);
    }

    public async Task<IActionResult> Watching()
    {
        var items = await _db.DocWatches.AsNoTracking().Where(w => w.UserId == Me).OrderByDescending(w => w.CreatedAt).Take(300).ToListAsync();
        ViewData["Title"] = "Chứng từ tôi theo dõi";
        return View(items);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveFilter(string area, string? name, string? query, string? returnUrl)
    {
        var existing = await _db.SavedFilters.CountAsync(f => f.UserId == Me && f.Area == area);
        if (string.IsNullOrWhiteSpace(area) || area.Length > 60) return BadRequest();
        if (CollabRules.ValidateFilter(name, query, existing) is string err) TempData["Error"] = I18n.T(err);
        else
        {
            var n = name!.Trim();
            var f = await _db.SavedFilters.FirstOrDefaultAsync(x => x.UserId == Me && x.Area == area && x.Name == n);
            if (f == null) _db.SavedFilters.Add(new SavedFilter { UserId = Me, Area = area, Name = n, Query = query!.Trim() }); else f.Query = query!.Trim();
            await _db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã lưu bộ lọc \"{0}\".", n);
        }
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : LocalRedirect("/");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteFilter(int id, string? returnUrl)
    {
        await _db.SavedFilters.Where(f => f.Id == id && f.UserId == Me).ExecuteDeleteAsync();
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : LocalRedirect("/");
    }
}

public class CollabViewComponent : ViewComponent
{
    private readonly EProcDbContext _db;
    public CollabViewComponent(EProcDbContext db) => _db = db;
    public async Task<IViewComponentResult> InvokeAsync(DocType type, int id)
    {
        var me = UserClaimsPrincipal.GetUserId();
        var comments = await _db.DocComments.AsNoTracking().Include(c => c.User).Where(c => c.DocumentType == type && c.DocumentId == id).OrderBy(c => c.CreatedAt).Take(200).ToListAsync();
        var watches = await _db.DocWatches.AsNoTracking().Where(w => w.DocumentType == type && w.DocumentId == id).Select(w => w.UserId).ToListAsync();
        return View(new CollabModel(type, id, comments, watches.Contains(me), watches.Count));
    }
}

public class SavedFiltersViewComponent : ViewComponent
{
    private readonly EProcDbContext _db;
    public SavedFiltersViewComponent(EProcDbContext db) => _db = db;
    public async Task<IViewComponentResult> InvokeAsync(string area)
    {
        var me = UserClaimsPrincipal.GetUserId();
        ViewBag.Area = area;
        return View(await _db.SavedFilters.AsNoTracking().Where(f => f.UserId == me && f.Area == area).OrderBy(f => f.Name).ToListAsync());
    }
}
