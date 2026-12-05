using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Ngân sách mua sắm theo phòng ban × nhóm hàng × năm. Ban Giám đốc / Quản trị lập; mua hàng xem toàn bộ; trưởng bộ phận xem phòng mình.</summary>
[Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director + "," + AppRoles.Buyer + "," + AppRoles.Approver)]
public class BudgetsController : Controller
{
    private readonly EProcDbContext _db;
    private readonly BudgetService _svc;
    private readonly ProcurementSettings _s;
    public BudgetsController(EProcDbContext db, BudgetService svc, IOptions<ProcurementSettings> s) { _db = db; _svc = svc; _s = s.Value; }

    private bool CanEdit => User.IsAdmin() || User.IsInRole(AppRoles.Director);
    private string? OwnDeptOnly => User.IsInRole(AppRoles.Approver) ? User.GetDepartment() : null;

    public class BudgetPage
    {
        public int Year { get; set; }
        public List<BudgetStatus> Rows { get; set; } = new();
        public bool CanEdit { get; set; }
        public Budget? Editing { get; set; }
        public string Mode { get; set; } = "Warn";
        public int WarnPercent { get; set; }
        public List<int> Years { get; set; } = new();
    }

    public async Task<IActionResult> Index(int? year, int? edit)
    {
        var y = year ?? DateTime.Today.Year;
        var rows = await _svc.StatusAsync(y);
        if (OwnDeptOnly is string d) rows = rows.Where(r => r.Budget.Department == d).ToList();
        var years = await _db.Budgets.Select(b => b.Year).Distinct().ToListAsync();
        years.AddRange(new[] { DateTime.Today.Year - 1, DateTime.Today.Year, DateTime.Today.Year + 1 });
        var vm = new BudgetPage
        {
            Year = y, Rows = rows, CanEdit = CanEdit, Mode = _s.BudgetControl, WarnPercent = _s.BudgetWarnPercent,
            Editing = CanEdit && edit.HasValue ? rows.FirstOrDefault(r => r.Budget.Id == edit)?.Budget : null,
            Years = years.Distinct().OrderBy(x => x).ToList()
        };
        ViewBag.Departments = await HttpContext.RequestServices.GetRequiredService<CatalogService>().SelectAsync(CatalogType.Department, vm.Editing?.Department);
        ViewBag.Categories = new SelectList(await _db.Categories.OrderBy(c => c.Name).ToListAsync(), "Id", "Name", vm.Editing?.CategoryId);
        ViewData["Title"] = "Ngân sách mua sắm";
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director)]
    public async Task<IActionResult> Save(Budget model)
    {
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Index), new { year = model.Year, edit = err != null && model.Id > 0 ? model.Id : (int?)null }); }
        if (model.Year is < 2000 or > 2100) return Back(I18n.T("Năm không hợp lệ."));
        if (model.Amount < 0) return Back(I18n.T("Ngân sách không được âm."));
        var catalog = HttpContext.RequestServices.GetRequiredService<CatalogService>();
        var old = model.Id > 0 ? await _db.Budgets.FindAsync(model.Id) : null;
        if (!await catalog.IsValidAsync(CatalogType.Department, model.Department, old?.Department)) return Back(I18n.T("Chọn phòng ban trong danh mục."));
        if (await _db.Budgets.AnyAsync(b => b.Year == model.Year && b.Department == model.Department && b.CategoryId == model.CategoryId && b.Id != model.Id))
            return Back(I18n.T("Đã có dòng ngân sách cho phòng ban / nhóm hàng này trong năm – sửa dòng đó."));
        var b = old ?? _db.Budgets.Add(new Budget { CreatedAt = DateTime.Now }).Entity;
        b.Year = model.Year; b.Department = model.Department.Trim(); b.CategoryId = model.CategoryId; b.Amount = model.Amount;
        b.Note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim(); b.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu ngân sách {0} năm {1}: {2} đ.", b.Department, b.Year, b.Amount.ToMoney());
        return RedirectToAction(nameof(Index), new { year = model.Year });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director)]
    public async Task<IActionResult> Delete(int id)
    {
        var b = await _db.Budgets.FindAsync(id);
        if (b == null) return NotFound();
        _db.Budgets.Remove(b);
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã xóa dòng ngân sách.");
        return RedirectToAction(nameof(Index), new { year = b.Year });
    }

    public class TransferPage { public int Year { get; set; } public List<BudgetTransfer> Items { get; set; } = new(); public List<BudgetStatus> Pools { get; set; } = new(); public bool CanDecide { get; set; } public bool CanRequest { get; set; } }

    private bool CanRequestTransfer => User.IsAdmin() || User.IsInRole(AppRoles.Director) || User.IsInRole(AppRoles.Buyer);

    /// <summary>Chuyển ngân sách giữa các dòng cùng năm, có duyệt</summary>
    public async Task<IActionResult> Transfers(int? year)
    {
        var y = year ?? DateTime.Today.Year;
        var items = await _db.BudgetTransfers.AsNoTracking().Include(t => t.FromBudget).ThenInclude(b => b!.Category).Include(t => t.ToBudget).ThenInclude(b => b!.Category)
            .Include(t => t.RequestedBy).Include(t => t.DecidedBy).Where(t => t.FromBudget!.Year == y).OrderByDescending(t => t.Id).Take(200).ToListAsync();
        ViewData["Title"] = "Chuyển ngân sách";
        return View(new TransferPage { Year = y, Items = items, Pools = await _svc.StatusAsync(y), CanDecide = User.IsAdmin() || User.IsInRole(AppRoles.Director), CanRequest = CanRequestTransfer });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestTransfer(int fromId, int toId, decimal amount, string? reason)
    {
        if (!CanRequestTransfer) return Forbid();
        var from = await _db.Budgets.FindAsync(fromId); var to = await _db.Budgets.FindAsync(toId);
        if (from == null || to == null) return NotFound();
        var avail = (await _svc.StatusAsync(from.Year)).FirstOrDefault(s => s.Budget.Id == from.Id)?.Available ?? 0;
        var pendingOut = await _db.BudgetTransfers.Where(t => t.FromBudgetId == from.Id && t.Status == BudgetTransferStatus.Requested).SumAsync(t => (decimal?)t.Amount) ?? 0;
        if (BudgetTransferRules.Validate(from, to, amount, avail - pendingOut, reason) is string err) { TempData["Error"] = I18n.T(err); return RedirectToAction(nameof(Transfers), new { year = from.Year }); }
        var t = new BudgetTransfer { Number = await DocNumbers.NextAsync(_db.BudgetTransfers.Select(x => x.Number), "CNS"), FromBudgetId = from.Id, ToBudgetId = to.Id, Amount = amount, Reason = reason!.Trim(), RequestedById = User.GetUserId() };
        _db.BudgetTransfers.Add(t);
        await _db.SaveChangesAsync();
        _db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.BudgetTransfer, DocumentId = t.Id, UserId = t.RequestedById, Action = $"Đề nghị chuyển ngân sách {t.Number}: {amount.ToMoney()} đ", Comment = t.Reason });
        var approvers = await _db.Users.Where(u => u.IsActive && (u.Role == AppRoles.Director || u.Role == AppRoles.Admin) && u.Id != t.RequestedById).Select(u => u.Id).ToListAsync();
        foreach (var uid in approvers) _db.Notifications.Add(new Notification { UserId = uid, Kind = NotificationKind.Action, Title = $"Đề nghị chuyển ngân sách {t.Number} chờ duyệt", Message = $"{from.Department} → {to.Department}: {amount.ToMoney()} đ", Url = "/Budgets/Transfers?year=" + from.Year });
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã gửi đề nghị {0}, chờ Giám đốc / Quản trị duyệt.", t.Number);
        return RedirectToAction(nameof(Transfers), new { year = from.Year });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director)]
    public async Task<IActionResult> DecideTransfer(int id, bool approve, string? note)
    {
        var t = await _db.BudgetTransfers.Include(x => x.FromBudget).Include(x => x.ToBudget).FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        var me = User.GetUserId(); var year = t.FromBudget!.Year;
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Transfers), new { year }); }
        if (t.Status != BudgetTransferStatus.Requested) return Back(I18n.T("Đề nghị đã được xử lý."));
        if (!BudgetTransferRules.CanDecide(t.RequestedById, me, User.IsAdmin())) return Back(I18n.T("Người đề nghị không tự duyệt đề nghị của mình."));
        if (!approve && string.IsNullOrWhiteSpace(note)) return Back(I18n.T("Nhập lý do từ chối."));
        if (approve)
        {
            var avail = (await _svc.StatusAsync(year)).FirstOrDefault(s => s.Budget.Id == t.FromBudgetId)?.Available ?? 0;
            if (BudgetTransferRules.Validate(t.FromBudget!, t.ToBudget!, t.Amount, avail, t.Reason) is string err) return Back(I18n.T(err));
            t.FromBudget!.Amount -= t.Amount; t.ToBudget!.Amount += t.Amount; t.FromBudget.UpdatedAt = t.ToBudget.UpdatedAt = DateTime.Now;
        }
        t.Status = approve ? BudgetTransferStatus.Approved : BudgetTransferStatus.Rejected; t.DecidedById = me; t.DecidedAt = DateTime.Now; t.DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        _db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.BudgetTransfer, DocumentId = t.Id, UserId = me, Action = (approve ? "Duyệt" : "Từ chối") + $" chuyển ngân sách {t.Number}", Comment = t.DecisionNote });
        _db.Notifications.Add(new Notification { UserId = t.RequestedById, Kind = approve ? NotificationKind.Info : NotificationKind.Warning, Title = $"Chuyển ngân sách {t.Number} đã được " + (approve ? "duyệt" : "từ chối"), Url = "/Budgets/Transfers?year=" + year });
        await _db.SaveChangesAsync();
        TempData["Success"] = approve ? I18n.T("Đã duyệt: ngân sách hai dòng được điều chỉnh.") : I18n.T("Đã từ chối.");
        return Back();
    }

    /// <summary>Lập ngân sách năm mới từ năm trước, điều chỉnh theo % (chỉ thêm dòng chưa có)</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director)]
    public async Task<IActionResult> CopyYear(int from, int to, decimal percent = 0)
    {
        if (from == to || to is < 2000 or > 2100) { TempData["Error"] = I18n.T("Năm không hợp lệ."); return RedirectToAction(nameof(Index), new { year = to }); }
        var src = await _db.Budgets.AsNoTracking().Where(b => b.Year == from).ToListAsync();
        var have = await _db.Budgets.Where(b => b.Year == to).Select(b => new { b.Department, b.CategoryId }).ToListAsync();
        var n = 0;
        foreach (var b in src.Where(b => !have.Any(h => h.Department == b.Department && h.CategoryId == b.CategoryId)))
        {
            _db.Budgets.Add(new Budget { Year = to, Department = b.Department, CategoryId = b.CategoryId, Amount = Math.Round(b.Amount * (1 + percent / 100m) / 1_000_000m) * 1_000_000m, Note = b.Note });
            n++;
        }
        await _db.SaveChangesAsync();
        TempData["Success"] = n == 0 ? I18n.T("Năm {0} đã có đủ các dòng của năm {1}.", to, from) : I18n.T("Đã tạo {0} dòng ngân sách năm {1} từ năm {2} ({3:+0.#;-0.#;0}%).", n, to, from, percent);
        return RedirectToAction(nameof(Index), new { year = to });
    }
}
