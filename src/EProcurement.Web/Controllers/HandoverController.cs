using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EProcurement.Web.Controllers;

/// <summary>Bàn giao công việc khi một người nghỉ việc / chuyển vị trí: liệt kê chứng từ còn mở, chuyển người phụ trách sang người khác, thu hồi ủy quyền</summary>
[Authorize(Roles = AppRoles.Admin)]
public class HandoverController : Controller
{
    private readonly EProcDbContext _db;
    private readonly IMemoryCache _cache;
    public HandoverController(EProcDbContext db, IMemoryCache cache) { _db = db; _cache = cache; }

    public class IndexPage { public List<(AppUser User, int Open)> Locked { get; set; } = new(); public List<AppUser> All { get; set; } = new(); }
    public class DetailPage
    {
        public AppUser User { get; set; } = null!;
        public List<HandoverRow> Rows { get; set; } = new();
        public List<AppUser> Targets { get; set; } = new();
        public bool LastOfRole { get; set; }
        public List<ApprovalDelegation> Delegations { get; set; } = new();
    }

    public async Task<IActionResult> Index()
    {
        var users = await _db.Users.AsNoTracking().OrderBy(u => u.FullName).ToListAsync();
        var page = new IndexPage { All = users };
        // Tài khoản đã khóa mà còn việc dở → cần bàn giao ngay
        foreach (var u in users.Where(u => !u.IsActive))
        {
            var open = (await UserLifecycle.OpenWorkAsync(_db, u.Id)).Sum(r => r.InScope + r.OtherEntities);
            if (open > 0) page.Locked.Add((u, open));
        }
        ViewData["Title"] = "Bàn giao công việc";
        return View(page);
    }

    public async Task<IActionResult> Details(int id)
    {
        var u = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (u == null) return NotFound();
        ViewData["Title"] = "Bàn giao công việc";
        return View(new DetailPage
        {
            User = u,
            Rows = await UserLifecycle.OpenWorkAsync(_db, id),
            Targets = await _db.Users.AsNoTracking().Where(x => x.IsActive && x.Id != id).OrderBy(x => x.FullName).ToListAsync(),
            LastOfRole = await UserLifecycle.IsLastHolderOfRoleAsync(_db, u),
            Delegations = await _db.ApprovalDelegations.AsNoTracking().Include(d => d.FromUser).Include(d => d.ToUser)
                .Where(d => d.RevokedAt == null && d.EndDate >= DateTime.Today && (d.FromUserId == id || d.ToUserId == id)).ToListAsync()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reassign(int id, int toUserId, List<string> kinds)
    {
        var from = await _db.Users.FindAsync(id);
        if (from == null) return NotFound();
        if (kinds.Count == 0) { TempData["Error"] = I18n.T("Chọn ít nhất một nhóm chứng từ để bàn giao."); return RedirectToAction(nameof(Details), new { id }); }
        var (access, err) = await UserLifecycle.TargetAccessAsync(_db, id, toUserId);
        if (err != null) { TempData["Error"] = I18n.T(err); return RedirectToAction(nameof(Details), new { id }); }
        var to = await _db.Users.FindAsync(toUserId);
        int moved = 0, skipped = 0; var parts = new List<string>();
        await using var tx = await _db.Database.BeginTransactionAsync();
        foreach (var k in UserLifecycle.Kinds.Where(k => kinds.Contains(k.Key)))
        {
            var (m, s, _) = await k.Move(_db, id, toUserId, access);
            moved += m; skipped += s;
            if (m > 0) parts.Add($"{I18n.T(k.Title)}: {m}");
        }
        if (moved > 0)
        {
            _db.Notifications.Add(new Notification
            {
                UserId = toUserId, Kind = NotificationKind.Action, Title = I18n.T("Bạn được bàn giao {0} chứng từ / công việc từ {1}", moved, from.FullName),
                Message = string.Join("; ", parts), Url = Url.Action("Index", "Approvals") ?? "/"
            });
        }
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        TempData["Success"] = moved == 0 ? I18n.T("Không có chứng từ nào để chuyển.") : I18n.T("Đã bàn giao {0} mục cho {1}: {2}.", moved, to!.FullName, string.Join("; ", parts));
        if (skipped > 0) TempData["Error"] = I18n.T("{0} mục chưa chuyển vì {1} không có quyền ở pháp nhân của chứng từ – thêm pháp nhân cho người nhận rồi bàn giao lại.", skipped, to!.FullName);
        return RedirectToAction(nameof(Details), new { id });
    }
}
