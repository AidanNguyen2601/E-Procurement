using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class StockRequestLineInput { public int ItemId { get; set; } public decimal Quantity { get; set; } public string? Note { get; set; } }
public class StockRequestForm
{
    public int WarehouseId { get; set; }
    public DateTime NeededDate { get; set; } = DateTime.Today;
    public string? Purpose { get; set; }
    public List<StockRequestLineInput> Lines { get; set; } = new();
}
public class IssueInput { public int LineId { get; set; } public decimal Quantity { get; set; } public string? Lot { get; set; } }

/// <summary>Quy tắc của phiếu cấp phát (thuần, để kiểm thử)</summary>
public static class StockRequestRules
{
    /// <summary>Người được duyệt: trưởng bộ phận (người duyệt cùng phòng ban), Giám đốc, quản trị; không tự duyệt phiếu của mình</summary>
    public static bool MayDecide(StockRequest r, int userId, string role, string department) =>
        r.RequesterId != userId && (role is AppRoles.Director or AppRoles.Admin || (role == AppRoles.Approver && string.Equals(department, r.Department, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Lỗi khi xuất: số xuất từ 0 đến số xin, có ít nhất một dòng, không làm âm tồn của kho</summary>
    public static List<string> IssueErrors(IEnumerable<(string Name, decimal Requested, decimal Issued, decimal OnHand)> lines)
    {
        var e = new List<string>(); var any = false;
        foreach (var (name, req, iss, onHand) in lines)
        {
            if (iss < 0 || iss > req) e.Add(I18n.T("\"{0}\": số xuất phải từ 0 đến số yêu cầu ({1}).", name, req.ToQty()));
            else if (iss > onHand) e.Add(I18n.T("\"{0}\": kho chỉ còn {1}.", name, onHand.ToQty()));
            if (iss > 0) any = true;
        }
        if (!any && e.Count == 0) e.Add(I18n.T("Nhập số xuất cho ít nhất một dòng, hoặc từ chối / hủy phiếu."));
        return e;
    }
}

/// <summary>
/// Yêu cầu cấp phát từ kho: mọi người lập phiếu xin hàng có sẵn → trưởng bộ phận duyệt → bộ phận mua hàng / kho xuất theo phiếu
/// (ghi xuất kho cho phòng ban, theo đúng kho). Xuất ít hơn số xin được khi kho thiếu.
/// </summary>
[Authorize]
public class StockRequestsController : ProcControllerBase
{
    public StockRequestsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }
    private int Work => HttpContext.RequestServices.GetRequiredService<ICurrentEntity>().WorkId;
    private string Role => User.IsInRole(AppRoles.Admin) ? AppRoles.Admin : User.IsInRole(AppRoles.Director) ? AppRoles.Director : User.IsInRole(AppRoles.Approver) ? AppRoles.Approver
        : User.IsInRole(AppRoles.Buyer) ? AppRoles.Buyer : User.IsInRole(AppRoles.Accountant) ? AppRoles.Accountant : AppRoles.Requester;

    /// <summary>Mua hàng, Giám đốc, kế toán, quản trị xem mọi phiếu; người duyệt xem phiếu của phòng mình; người khác xem phiếu mình lập</summary>
    private IQueryable<StockRequest> Visible()
    {
        var q = Db.StockRequests.AsQueryable();
        if (User.IsPurchasing() || User.IsInRole(AppRoles.Director) || User.IsInRole(AppRoles.Accountant)) return q;
        var me = Me; var dept = User.GetDepartment();
        return User.IsInRole(AppRoles.Approver) ? q.Where(r => r.RequesterId == me || r.Department == dept) : q.Where(r => r.RequesterId == me);
    }

    public async Task<IActionResult> Index(StockRequestStatus? status)
    {
        var q = Visible().AsNoTracking().Include(r => r.Warehouse).Include(r => r.Requester).Include(r => r.Lines);
        var list = status.HasValue ? q.Where(r => r.Status == status) : q;
        ViewBag.Status = status; ViewData["Title"] = "Yêu cầu cấp phát từ kho";
        return View(await list.OrderByDescending(r => r.Id).PageAsync(this));
    }

    private async Task LoadFormAsync(int? warehouseId)
    {
        await WarehouseStock.EnsureDefaultAsync(Db, Work);
        var whs = await Db.Warehouses.AsNoTracking().Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code).ToListAsync();
        var wid = warehouseId ?? whs.FirstOrDefault()?.Id ?? 0;
        var stock = await WarehouseStock.LoadAsync(Db);
        ViewBag.Warehouses = whs; ViewBag.WarehouseId = wid;
        ViewBag.Items = await Db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Item!.Code)
            .Select(p => new { p.ItemId, p.Item!.Code, p.Item.Name, p.Item.Unit }).ToListAsync()
            .ContinueWith(t => t.Result.Select(i => (i.ItemId, i.Code, i.Name, i.Unit, OnHand: stock.GetValueOrDefault((i.ItemId, wid)))).ToList());
    }

    public async Task<IActionResult> Create(int? warehouseId)
    {
        await LoadFormAsync(warehouseId);
        return View(new StockRequestForm { WarehouseId = (int)ViewBag.WarehouseId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StockRequestForm f)
    {
        var errors = new List<string>();
        var lines = (f.Lines ?? new()).Where(l => l.Quantity > 0).GroupBy(l => l.ItemId).Select(g => new StockRequestLineInput { ItemId = g.Key, Quantity = g.Sum(x => x.Quantity), Note = g.First().Note }).ToList();
        if (!await Db.Warehouses.AnyAsync(w => w.Id == f.WarehouseId && w.IsActive)) errors.Add(I18n.T("Chọn kho đang dùng."));
        if (lines.Count == 0) errors.Add(I18n.T("Nhập số lượng cho ít nhất một mặt hàng."));
        if (lines.Any(l => Math.Round(l.Quantity, 2) != l.Quantity)) errors.Add(I18n.T("Số lượng tối đa hai chữ số thập phân."));
        var ids = lines.Select(l => l.ItemId).ToList();
        if (await Db.ItemStockPolicies.CountAsync(p => p.IsActive && ids.Contains(p.ItemId)) != ids.Count) errors.Add(I18n.T("Chỉ xin được mặt hàng đang theo dõi tồn kho."));
        if (f.NeededDate.Date < DateTime.Today) errors.Add(I18n.T("Ngày cần không được ở quá khứ."));
        var dept = User.GetDepartment();
        if (string.IsNullOrWhiteSpace(dept)) errors.Add(I18n.T("Tài khoản chưa có phòng ban."));
        if (errors.Count > 0)
        {
            foreach (var e in errors) ModelState.AddModelError(string.Empty, e);
            await LoadFormAsync(f.WarehouseId);
            return View(f);
        }
        var r = new StockRequest
        {
            Number = await DocNumbers.NextAsync(Db.StockRequests.Select(x => x.Number), "XK"), RequesterId = Me, Department = dept, WarehouseId = f.WarehouseId,
            NeededDate = f.NeededDate.Date, Purpose = Clip(f.Purpose, 500)
        };
        foreach (var l in lines) r.Lines.Add(new StockRequestLine { ItemId = l.ItemId, Quantity = l.Quantity, Note = Clip(l.Note, 300) });
        // Giám đốc / quản trị tự lập thì không cần duyệt thêm
        if (Role is AppRoles.Director or AppRoles.Admin) { r.Status = StockRequestStatus.Approved; r.DecidedById = Me; r.DecidedAt = DateTime.Now; r.DecisionNote = "Người lập có quyền duyệt"; }
        Db.StockRequests.Add(r);
        await Db.SaveChangesAsync();
        Log(DocType.StockRequest, r.Id, r.Status == StockRequestStatus.Approved ? "Lập yêu cầu cấp phát – tự duyệt" : "Lập yêu cầu cấp phát, gửi trưởng bộ phận duyệt", $"{r.Lines.Count} mặt hàng");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lập {0}.", r.Number);
        return RedirectToAction(nameof(Details), new { id = r.Id });
    }

    private static string? Clip(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length > max ? s.Trim()[..max] : s.Trim();

    private Task<StockRequest?> LoadAsync(int id, bool track = false)
    {
        var q = Visible().Include(r => r.Warehouse).Include(r => r.Requester).Include(r => r.DecidedBy).Include(r => r.IssuedBy).Include(r => r.Lines).ThenInclude(l => l.Item).AsSplitQuery();
        return track ? q.FirstOrDefaultAsync(r => r.Id == id) : q.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
    }

    public async Task<IActionResult> Details(int id)
    {
        var r = await LoadAsync(id);
        if (r == null) return NotFound();
        var stock = await WarehouseStock.LoadAsync(Db, r.Lines.Select(l => l.ItemId).ToList());
        ViewBag.OnHand = r.Lines.ToDictionary(l => l.Id, l => stock.GetValueOrDefault((l.ItemId, r.WarehouseId)));
        var lots = await LotStock.LoadAsync(Db, r.Lines.Select(l => l.ItemId).ToList());
        ViewBag.Lots = lots.Where(l => l.WarehouseId == r.WarehouseId).ToLookup(l => l.ItemId);
        ViewBag.Issued = await Db.StockMovements.AsNoTracking().Where(m => m.StockRequestId == id).OrderBy(m => m.Id).ToListAsync();
        ViewBag.MayDecide = r.Status == StockRequestStatus.Pending && StockRequestRules.MayDecide(r, Me, Role, User.GetDepartment());
        if (r.Status == StockRequestStatus.Pending && !string.Equals(Settings.BudgetControl, "Off", StringComparison.OrdinalIgnoreCase)
            && await HttpContext.RequestServices.GetRequiredService<BudgetService>().CheckAsync(r) is { } check) ViewBag.Budget = BudgetService.Problem(check);
        ViewBag.History = await HistoryAsync(DocType.StockRequest, id);
        ViewData["RowVersion"] = Concurrency.Token(r);
        return View(r);
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequireSignature(DocType.StockRequest)]
    public async Task<IActionResult> Decide(int id, bool approve, string? comment)
    {
        var r = await LoadAsync(id, track: true);
        if (r == null) return NotFound();
        IActionResult Back() => RedirectToAction(nameof(Details), new { id });
        if (r.Status != StockRequestStatus.Pending) { TempData["Error"] = I18n.T("Phiếu không còn chờ duyệt."); return Back(); }
        if (!StockRequestRules.MayDecide(r, Me, Role, User.GetDepartment())) return Forbid();
        if (!approve && string.IsNullOrWhiteSpace(comment)) { TempData["Error"] = I18n.T("Nhập lý do từ chối."); return Back(); }
        if (approve && !string.Equals(Settings.BudgetControl, "Off", StringComparison.OrdinalIgnoreCase)
            && await HttpContext.RequestServices.GetRequiredService<BudgetService>().CheckAsync(r) is { } check && BudgetService.Problem(check) is string budget)
        {
            if (string.Equals(Settings.BudgetControl, "Block", StringComparison.OrdinalIgnoreCase)) { TempData["Error"] = I18n.T("Không duyệt được – vượt / chưa có ngân sách: ") + budget; return Back(); }
            if (string.IsNullOrWhiteSpace(comment)) { TempData["Error"] = I18n.T("Phiếu vượt / chưa có ngân sách – nhập ý kiến (lý do chấp thuận) khi duyệt. ") + budget; return Back(); }
            comment = $"{comment.Trim()} [Duyệt vượt ngân sách: {BudgetService.Problem(check, localize: false)}]";
        }
        r.Status = approve ? StockRequestStatus.Approved : StockRequestStatus.Rejected; r.DecidedById = Me; r.DecidedAt = DateTime.Now; r.DecisionNote = Clip(comment, 500);
        Log(DocType.StockRequest, id, approve ? "Trưởng bộ phận duyệt yêu cầu cấp phát" : "Từ chối yêu cầu cấp phát", r.DecisionNote);
        await Db.SaveChangesAsync();
        TempData["Success"] = approve ? I18n.T("Đã duyệt {0}, chờ kho xuất hàng.", r.Number) : I18n.T("Đã từ chối {0}.", r.Number);
        return Back();
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Issue(int id, List<IssueInput> issue, DateTime? date)
    {
        var r = await LoadAsync(id, track: true);
        if (r == null) return NotFound();
        IActionResult Back() => RedirectToAction(nameof(Details), new { id });
        if (r.Status != StockRequestStatus.Approved) { TempData["Error"] = I18n.T("Chỉ xuất kho cho phiếu đã duyệt."); return Back(); }
        var d = (date ?? DateTime.Today).Date;
        if (d > DateTime.Today) { TempData["Error"] = I18n.T("Ngày không được ở tương lai."); return Back(); }
        var stock = await WarehouseStock.LoadAsync(Db, r.Lines.Select(l => l.ItemId).ToList());
        var qty = r.Lines.ToDictionary(l => l.Id, l => (issue ?? new()).FirstOrDefault(x => x.LineId == l.Id)?.Quantity ?? 0);
        var errors = StockRequestRules.IssueErrors(r.Lines.Select(l => (l.Item?.Name ?? "?", l.Quantity, qty[l.Id], stock.GetValueOrDefault((l.ItemId, r.WarehouseId)))));
        if (errors.Count > 0) { TempData["Error"] = string.Join(" ", errors); return Back(); }
        // chia theo lô cho mọi dòng trước khi ghi, để lỗi ở một dòng không để lại dòng khác dở dang
        var lots = await LotStock.LoadAsync(Db, r.Lines.Select(l => l.ItemId).ToList());
        var picks = new Dictionary<int, List<LotPick>>();
        foreach (var l in r.Lines.Where(l => qty[l.Id] > 0))
        {
            var (p, lotError) = LotStock.Allocate(qty[l.Id], issue?.FirstOrDefault(x => x.LineId == l.Id)?.Lot, lots.Where(x => x.ItemId == l.ItemId && x.WarehouseId == r.WarehouseId),
                stock.GetValueOrDefault((l.ItemId, r.WarehouseId)), d, skipExpired: true);
            if (lotError != null) { TempData["Error"] = l.Item?.Name + ": " + lotError; return Back(); }
            picks[l.Id] = p;
        }
        foreach (var l in r.Lines)
        {
            l.IssuedQty = qty[l.Id];
            foreach (var pick in picks.GetValueOrDefault(l.Id) ?? new())
                Db.StockMovements.Add(new StockMovement { ItemId = l.ItemId, Type = StockMovementType.Issue, Quantity = pick.Qty, LotNo = pick.LotNo, LotExpiry = pick.Expiry, Date = d, WarehouseId = r.WarehouseId, Department = r.Department,
                    StockRequestId = r.Id, Note = $"Cấp phát {r.Number}", UserId = Me });
        }
        r.Status = StockRequestStatus.Issued; r.IssuedById = Me; r.IssuedAt = DateTime.Now;
        var shortLines = r.Lines.Count(l => l.IssuedQty < l.Quantity);
        Log(DocType.StockRequest, id, "Xuất kho theo yêu cầu cấp phát", shortLines > 0 ? $"{shortLines} mặt hàng xuất thiếu so với yêu cầu" : null);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã xuất kho theo {0}.", r.Number);
        return Back();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var r = await LoadAsync(id, track: true);
        if (r == null) return NotFound();
        IActionResult Back() => RedirectToAction(nameof(Details), new { id });
        if (r.Status is not (StockRequestStatus.Pending or StockRequestStatus.Approved)) { TempData["Error"] = I18n.T("Phiếu đã xử lý xong, không hủy được."); return Back(); }
        if (r.RequesterId != Me && !User.IsPurchasing()) return Forbid();
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = I18n.T("Nhập lý do hủy."); return Back(); }
        r.Status = StockRequestStatus.Cancelled; r.DecisionNote = Clip(reason, 500);
        Log(DocType.StockRequest, id, "Hủy yêu cầu cấp phát", r.DecisionNote);
        await Db.SaveChangesAsync();
        return Back();
    }
}
