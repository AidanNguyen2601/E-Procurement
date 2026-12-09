using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Quản trị người dùng & phân quyền – chỉ Admin</summary>
[Authorize(Roles = AppRoles.Admin)]
public class UsersController : Controller
{
    private readonly EProcDbContext _db;
    private readonly IPasswordHasher<AppUser> _hasher;

    public UsersController(EProcDbContext db, IPasswordHasher<AppUser> hasher)
    {
        _db = db;
        _hasher = hasher;
    }

    public async Task<IActionResult> Index()
    {
        return View(await _db.Users.OrderBy(u => u.Department).ThenBy(u => u.Username).ToListAsync());
    }

    public async Task<IActionResult> Create()
    {
        LoadRoles();
        await LoadEntitiesAsync();
        var cur = HttpContext.RequestServices.GetRequiredService<ICurrentEntity>();
        return View("Form", new UserFormViewModel { EntityIds = new List<int> { cur.WorkId }, DefaultEntityId = cur.WorkId });
    }

    public async Task<IActionResult> Edit(int id)
    {
        var u = await _db.Users.FindAsync(id);
        if (u == null) return NotFound();
        LoadRoles();
        await LoadEntitiesAsync();
        ViewBag.TwoFactor = u.TwoFactorEnabled;
        ViewBag.MobileSessions = await _db.MobileSessions.AsNoTracking().Where(s => s.UserId == u.Id && s.RevokedAt == null && s.ExpiresAt > DateTime.Now).OrderByDescending(s => s.LastUsedAt).ToListAsync();
        var mem = await _db.UserEntities.Where(x => x.UserId == u.Id).ToListAsync();
        return View("Form", new UserFormViewModel
        {
            Id = u.Id, MustChangePassword = u.MustChangePassword, Username = u.Username, FullName = u.FullName, Email = u.Email, Department = u.Department, Role = u.Role, IsActive = u.IsActive,
            IsGroupLevel = u.IsGroupLevel, EntityIds = mem.Select(x => x.CompanyId).ToList(), DefaultEntityId = mem.FirstOrDefault(x => x.IsDefault)?.CompanyId ?? mem.FirstOrDefault()?.CompanyId ?? 0
        });
    }

    /// <summary>Thu hồi thiết bị điện thoại của một người dùng (mất máy): một thiết bị, hoặc tất cả khi không chỉ định</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeMobileSessions(int id, int? sessionId)
    {
        var list = await _db.MobileSessions.Where(s => s.UserId == id && s.RevokedAt == null && (sessionId == null || s.Id == sessionId)).ToListAsync();
        foreach (var s in list) s.RevokedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã thu hồi {0} thiết bị điện thoại.", list.Count);
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>Đặt lại xác thực hai lớp khi người dùng mất điện thoại và mã khôi phục (người đó phải bật lại)</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetTwoFactor(int id)
    {
        var u = await _db.Users.FindAsync(id);
        if (u == null) return NotFound();
        TwoFactorService.Reset(u);
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã đặt lại xác thực hai lớp của {0}.", u.Username);
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(UserFormViewModel vm)
    {
        if (!AppRoles.All.Contains(vm.Role)) ModelState.AddModelError(nameof(vm.Role), I18n.T("Vai trò không hợp lệ"));
        if (await _db.Users.AnyAsync(u => u.Username == vm.Username && u.Id != vm.Id))
            ModelState.AddModelError(nameof(vm.Username), I18n.T("Tên đăng nhập đã tồn tại"));
        if (vm.Id == 0 && string.IsNullOrWhiteSpace(vm.Password))
            ModelState.AddModelError(nameof(vm.Password), I18n.T("Vui lòng nhập mật khẩu"));
        if (!string.IsNullOrWhiteSpace(vm.Password))
            foreach (var w in PasswordPolicy.Check(vm.Password, vm.Username, vm.Email)) ModelState.AddModelError(nameof(vm.Password), I18n.T(w));
        if (vm.Id == User.GetUserId() && (!vm.IsActive || vm.Role != AppRoles.Admin))
            ModelState.AddModelError(string.Empty, I18n.T("Không thể tự khóa hoặc hạ quyền tài khoản đang đăng nhập."));
        var oldDept = vm.Id == 0 ? null : await _db.Users.Where(u => u.Id == vm.Id).Select(u => u.Department).FirstOrDefaultAsync();
        if (!await HttpContext.RequestServices.GetRequiredService<CatalogService>().IsValidAsync(CatalogType.Department, vm.Department, oldDept))
            ModelState.AddModelError(nameof(vm.Department), I18n.T("Chọn phòng ban trong danh mục"));
        if (vm.EntityIds.Count == 0 && !vm.IsGroupLevel) ModelState.AddModelError(nameof(vm.EntityIds), I18n.T("Chọn ít nhất một pháp nhân cho người dùng."));
        if (!ModelState.IsValid)
        {
            LoadRoles();
            await LoadEntitiesAsync();
            return View("Form", vm);
        }

        AppUser? user;
        if (vm.Id == 0) { user = new AppUser(); _db.Users.Add(user); }
        else
        {
            user = await _db.Users.FindAsync(vm.Id);
            if (user == null) return NotFound();
        }
        user.Username = vm.Username;
        user.FullName = vm.FullName;
        user.Email = vm.Email;
        user.Department = vm.Department.Trim();
        var roleChanged = vm.Id != 0 && user.Role != vm.Role;   // so trước khi gán
        user.Role = vm.Role;
        var wasActive = user.IsActive && vm.Id != 0;
        user.IsActive = vm.IsActive;
        user.IsGroupLevel = vm.IsGroupLevel;
        if (!string.IsNullOrWhiteSpace(vm.Password)) { user.PasswordHash = _hasher.HashPassword(user, vm.Password); user.FailedLogins = 0; user.LockoutEnd = null; user.PasswordChangedAt = DateTime.Now; }
        // Mật khẩu do quản trị đặt: người đó phải đổi ngay (trừ khi quản trị tự đổi của mình); có thể tick bắt đổi thủ công
        var sec = await HttpContext.RequestServices.GetRequiredService<SettingsStore>().GetAsync(SettingsStore.Security, () => new SecuritySettings());
        if (vm.Id != User.GetUserId()) user.MustChangePassword = vm.MustChangePassword || (!string.IsNullOrWhiteSpace(vm.Password) && sec.ForceChangeOnReset);
        else user.MustChangePassword = false;
        await _db.SaveChangesAsync();
        await SyncEntitiesAsync(user.Id, vm);
        var cache = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();
        UserLifecycle.InvalidateSession(cache, user.Id);   // khóa / đổi vai trò có hiệu lực với phiên đang mở
        TempData["Success"] = I18n.T("Đã lưu tài khoản {0}.", user.Username);
        if (wasActive && !user.IsActive)
        {
            var revoked = await UserLifecycle.RevokeDelegationsAsync(_db, cache, user.Id);
            await _db.SaveChangesAsync();
            var open = (await UserLifecycle.OpenWorkAsync(_db, user.Id)).Sum(r => r.InScope + r.OtherEntities);
            TempData["Success"] = I18n.T("Đã khóa tài khoản {0}; phiên đang đăng nhập bị ngắt trong vài chục giây.", user.Username) + (revoked > 0 ? " " + I18n.T("Đã thu hồi {0} ủy quyền duyệt.", revoked) : "");
            if (open > 0) { TempData["Error"] = I18n.T("{0} còn {1} chứng từ / công việc đang mở – cần bàn giao cho người khác.", user.FullName, open); return RedirectToAction("Details", "Handover", new { id = user.Id }); }
        }
        else if (roleChanged) TempData["Success"] += " " + I18n.T("Vai trò thay đổi – phiên đang đăng nhập của người này sẽ phải đăng nhập lại.");
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadEntitiesAsync() => ViewBag.Entities = await _db.LegalEntities.AsNoTracking().Where(e => e.IsActive).OrderBy(e => e.Id).ToListAsync();

    /// <summary>Đồng bộ danh sách pháp nhân của người dùng (một người có thể thuộc nhiều pháp nhân, có một pháp nhân mặc định)</summary>
    private async Task SyncEntitiesAsync(int userId, UserFormViewModel vm)
    {
        var ids = vm.EntityIds.Distinct().ToList();
        if (ids.Count == 0) ids.Add(HttpContext.RequestServices.GetRequiredService<ICurrentEntity>().WorkId);
        var def = ids.Contains(vm.DefaultEntityId) ? vm.DefaultEntityId : ids[0];
        var old = await _db.UserEntities.Where(x => x.UserId == userId).ToListAsync();
        _db.UserEntities.RemoveRange(old.Where(x => !ids.Contains(x.CompanyId)));
        foreach (var id in ids)
        {
            var m = old.FirstOrDefault(x => x.CompanyId == id) ?? _db.UserEntities.Add(new UserEntity { UserId = userId, CompanyId = id }).Entity;
            m.IsDefault = id == def;
        }
        await _db.SaveChangesAsync();
    }

    private void LoadRoles()
    {
        ViewBag.Roles = new SelectList(AppRoles.All.Select(r => new { Value = r, Text = AppRoles.DisplayName(r) }), "Value", "Text");
        ViewBag.Departments = _db.Users.Select(u => u.Department).Distinct().OrderBy(d => d).ToList();
    }
}
