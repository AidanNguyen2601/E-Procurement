using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public class FlowStepInput
{
    public int Order { get; set; } = 1;
    public string? Name { get; set; }
    public string? Approver { get; set; }
    public bool RequireAll { get; set; } = true;
    public decimal MinAmount { get; set; }
    public int SlaHours { get; set; }
    public string? EscalateTo { get; set; }
}

public class FlowForm
{
    public int Id { get; set; }
    public string? Name { get; set; }
    public DocType DocumentType { get; set; } = DocType.PR;
    public int CompanyId { get; set; }
    public string? Department { get; set; }
    public int? CategoryId { get; set; }
    public decimal MinAmount { get; set; }
    public decimal? MaxAmount { get; set; }
    public bool SkipWeekend { get; set; }
    public bool IsActive { get; set; }
    public List<FlowStepInput> Steps { get; set; } = new();
}

/// <summary>Cấu hình luồng duyệt đề nghị / đơn hàng (Quản trị)</summary>
[Authorize(Roles = AppRoles.Admin)]
public class ApprovalFlowsController : Controller
{
    private readonly EProcDbContext _db;
    private readonly ApprovalFlowService _flows;
    public ApprovalFlowsController(EProcDbContext db, ApprovalFlowService flows) { _db = db; _flows = flows; }

    public class SimStep { public int Order { get; set; } public string Name { get; set; } = ""; public string Approver { get; set; } = ""; public bool RequireAll { get; set; } public string Due { get; set; } = ""; public string EscalateTo { get; set; } = ""; public List<string> People { get; set; } = new(); }
    public class Page
    {
        public List<ApprovalFlow> Flows { get; set; } = new();
        public Dictionary<int, string> Names { get; set; } = new();
        public Dictionary<int, string> Companies { get; set; } = new();
        /// <summary>Kết quả thử luồng: null = chưa thử</summary>
        public ApprovalFlow? SimFlow { get; set; }
        public bool Simulated { get; set; }
        public List<SimStep> SimSteps { get; set; } = new();
    }

    /// <summary>Danh sách luồng và công cụ thử: với phòng ban, nhóm hàng, giá trị cho trước thì chứng từ đi luồng nào, ai duyệt</summary>
    public async Task<IActionResult> Index(DocType simType = DocType.PR, string? simDepartment = null, int? simCategory = null, decimal? simAmount = null)
    {
        var vm = new Page { Flows = await _db.ApprovalFlows.AsNoTracking().Include(f => f.Steps).Include(f => f.Category).OrderBy(f => f.DocumentType).ThenByDescending(f => f.IsActive).ThenBy(f => f.Name).ToListAsync() };
        vm.Names = await _flows.NamesAsync(vm.Flows.SelectMany(f => f.Steps).SelectMany(s => new[] { s.Approver, s.EscalateTo }));
        vm.Companies = await _db.LegalEntities.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Name);
        if (simAmount.HasValue)
        {
            vm.Simulated = true;
            var cats = new HashSet<int>(); var parents = await _db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.ParentId);
            for (int? c = simCategory; c is int x && cats.Add(x); c = parents.GetValueOrDefault(x)) { }
            var company = HttpContext.RequestServices.GetRequiredService<ICurrentEntity>().WorkId;
            vm.SimFlow = await _flows.MatchAsync(simType, company, simDepartment, cats, simAmount.Value);
            if (vm.SimFlow != null)
                foreach (var s in ApprovalFlowRules.Applicable(vm.SimFlow, simAmount.Value))
                {
                    var code = s.Approver == ApprovalFlowRules.Dept ? ApprovalFlowRules.DeptOf(simDepartment ?? "") : s.Approver;
                    var ids = await ApprovalActors.HoldersAsync(_db, code);
                    vm.SimSteps.Add(new SimStep
                    {
                        Order = s.Order, Name = s.Name, RequireAll = s.RequireAll, Approver = ApprovalActors.Text(s.Approver, vm.Names), EscalateTo = ApprovalActors.Text(s.EscalateTo, vm.Names),
                        Due = s.SlaHours > 0 ? I18n.T("{0} giờ", s.SlaHours) : "",
                        People = await _db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).OrderBy(u => u.FullName).Select(u => u.FullName).ToListAsync()
                    });
                }
        }
        ViewBag.SimType = simType; ViewBag.SimDepartment = simDepartment; ViewBag.SimCategory = simCategory; ViewBag.SimAmount = simAmount;
        await LoadListsAsync();
        ViewData["Title"] = "Luồng duyệt";
        return View(vm);
    }

    /// <param name="template">default = mẫu hai cấp giống quy tắc mặc định, có chuyển cấp khi quá hạn</param>
    public async Task<IActionResult> Edit(int? id, DocType type = DocType.PR, string? template = null)
    {
        FlowForm f;
        if (id.HasValue)
        {
            var e = await _db.ApprovalFlows.AsNoTracking().Include(x => x.Steps).FirstOrDefaultAsync(x => x.Id == id);
            if (e == null) return NotFound();
            f = new FlowForm
            {
                Id = e.Id, Name = e.Name, DocumentType = e.DocumentType, CompanyId = e.CompanyId, Department = e.Department, CategoryId = e.CategoryId, MinAmount = e.MinAmount, MaxAmount = e.MaxAmount, SkipWeekend = e.SkipWeekend, IsActive = e.IsActive,
                Steps = e.Steps.OrderBy(s => s.Order).ThenBy(s => s.Id).Select(s => new FlowStepInput { Order = s.Order, Name = s.Name, Approver = s.Approver, RequireAll = s.RequireAll, MinAmount = s.MinAmount, SlaHours = s.SlaHours, EscalateTo = s.EscalateTo }).ToList()
            };
            ViewData["RowVersion"] = Concurrency.Token(e);
        }
        else
        {
            f = new FlowForm { DocumentType = ApprovalFlowRules.DocTypes.Contains(type) ? type : DocType.PR, SkipWeekend = true, IsActive = true };
            var director = ApprovalFlowRules.Role(AppRoles.Director);
            if (template == "default" && f.DocumentType is DocType.PR or DocType.PO)
            {
                var matrix = HttpContext.RequestServices.GetRequiredService<ApprovalMatrix>();
                f.Name = f.DocumentType == DocType.PR ? I18n.T("Duyệt đề nghị hai cấp") : I18n.T("Duyệt đơn hàng vượt ngưỡng");
                if (f.DocumentType == DocType.PR)
                {
                    f.Steps.Add(new FlowStepInput { Order = 1, Name = I18n.T("Trưởng bộ phận"), Approver = ApprovalFlowRules.Dept, SlaHours = 24, EscalateTo = director });
                    f.Steps.Add(new FlowStepInput { Order = 2, Name = I18n.T("Giám đốc"), Approver = director, MinAmount = await matrix.LimitAsync(ApprovalLimitType.PrDirector, null), SlaHours = 48 });
                }
                else f.Steps.Add(new FlowStepInput { Order = 1, Name = I18n.T("Giám đốc"), Approver = director, MinAmount = await matrix.LimitAsync(ApprovalLimitType.PoDirector, null), SlaHours = 48 });
            }
            else f.Steps.Add(new FlowStepInput());
        }
        return await FormAsync(f);
    }

    private async Task<IActionResult> FormAsync(FlowForm f)
    {
        await LoadListsAsync();
        ViewData["Title"] = f.Id == 0 ? "Thêm luồng duyệt" : "Sửa luồng duyệt";
        return View("Edit", f);
    }

    private async Task LoadListsAsync()
    {
        ViewBag.Departments = await HttpContext.RequestServices.GetRequiredService<CatalogService>().SelectAsync(CatalogType.Department, null);
        ViewBag.Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.Code).Select(c => new KeyValuePair<int, string>(c.Id, c.Code + " – " + c.Name)).ToListAsync();
        ViewBag.Companies = await _db.LegalEntities.AsNoTracking().Where(e => e.IsActive).OrderBy(e => e.Id).Select(e => new KeyValuePair<int, string>(e.Id, e.Name)).ToListAsync();
        ViewBag.Users = await _db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.FullName).Select(u => new KeyValuePair<int, string>(u.Id, u.FullName + " (" + u.Department + ")")).ToListAsync();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(FlowForm f)
    {
        static string? T(string? s, int max) { s = s?.Trim(); return string.IsNullOrEmpty(s) ? null : s.Length > max ? s[..max] : s; }
        f.Steps = f.Steps.Where(s => !string.IsNullOrWhiteSpace(s.Name) || !string.IsNullOrWhiteSpace(s.Approver)).ToList();
        ApprovalFlow e;
        if (f.Id == 0) e = new ApprovalFlow();
        else
        {
            var found = await _db.ApprovalFlows.Include(x => x.Steps).FirstOrDefaultAsync(x => x.Id == f.Id);
            if (found == null) return NotFound();
            e = found;
        }
        // dựng thử và kiểm trước, chỉ đụng tới bản ghi đang theo dõi khi hợp lệ
        var draft = new ApprovalFlow
        {
            Name = T(f.Name, 150) ?? "", DocumentType = f.DocumentType, CompanyId = f.CompanyId, Department = T(f.Department, 100), CategoryId = f.CategoryId, MinAmount = Math.Round(f.MinAmount, 0),
            MaxAmount = f.MaxAmount is > 0 ? Math.Round(f.MaxAmount.Value, 0) : null,
            Steps = f.Steps.Select(s => new ApprovalFlowStep { Order = s.Order, Name = T(s.Name, 100) ?? "", Approver = s.Approver ?? "", MinAmount = Math.Round(s.MinAmount, 0), SlaHours = s.SlaHours, EscalateTo = T(s.EscalateTo, 120), RequireAll = s.RequireAll }).ToList()
        };
        // các bước song song dùng chung một cách tính: theo bước đầu tiên của nhóm
        foreach (var g in draft.Steps.GroupBy(s => s.Order)) foreach (var s in g) s.RequireAll = g.First().RequireAll;
        var errors = ApprovalFlowRules.Validate(draft);
        var userIds = draft.Steps.SelectMany(s => new[] { s.Approver, s.EscalateTo }).Select(ApprovalFlowRules.UserIdOf).OfType<int>().Distinct().ToList();
        if (await _db.Users.CountAsync(u => userIds.Contains(u.Id) && u.IsActive) != userIds.Count) errors.Add(I18n.T("Có người duyệt không còn hoạt động – chọn người khác."));
        if (errors.Count > 0 || !ModelState.IsValid)
        {
            TempData["Error"] = errors.Count > 0 ? string.Join(" ", errors) : I18n.T("Số liệu không hợp lệ.");
            if (f.Steps.Count == 0) f.Steps.Add(new FlowStepInput());
            return await FormAsync(f);
        }
        e.Name = draft.Name; e.DocumentType = draft.DocumentType; e.CompanyId = draft.CompanyId; e.Department = draft.Department; e.CategoryId = draft.CategoryId; e.MinAmount = draft.MinAmount; e.MaxAmount = draft.MaxAmount;
        e.SkipWeekend = f.SkipWeekend; e.IsActive = f.IsActive; e.UpdatedAt = DateTime.Now; e.UpdatedById = User.GetUserId();
        _db.ApprovalFlowSteps.RemoveRange(e.Steps); e.Steps.Clear();
        foreach (var s in draft.Steps) e.Steps.Add(s);
        if (f.Id == 0) _db.ApprovalFlows.Add(e);
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu luồng \"{0}\". Áp dụng cho chứng từ gửi duyệt từ bây giờ; chứng từ đang chờ giữ các bước cũ.", e.Name);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        var e = await _db.ApprovalFlows.FindAsync(id);
        if (e == null) return NotFound();
        e.IsActive = !e.IsActive; e.UpdatedAt = DateTime.Now; e.UpdatedById = User.GetUserId();
        await _db.SaveChangesAsync();
        TempData["Success"] = e.IsActive ? I18n.T("Đã bật luồng \"{0}\".", e.Name) : I18n.T("Đã tắt luồng \"{0}\". Chứng từ đang chờ vẫn chạy hết các bước.", e.Name);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var e = await _db.ApprovalFlows.Include(x => x.Steps).FirstOrDefaultAsync(x => x.Id == id);
        if (e == null) return NotFound();
        _db.ApprovalFlowSteps.RemoveRange(e.Steps); _db.ApprovalFlows.Remove(e);
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã xóa luồng \"{0}\". Chứng từ đang chờ vẫn chạy hết các bước.", e.Name);
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>Các bước duyệt của một chứng từ đi theo luồng cấu hình (không hiện gì nếu chứng từ theo quy tắc mặc định)</summary>
public class ApprovalStepsViewComponent : ViewComponent
{
    private readonly ApprovalFlowService _flows;
    public ApprovalStepsViewComponent(ApprovalFlowService flows) => _flows = flows;
    public async Task<IViewComponentResult> InvokeAsync(DocType type, int id)
    {
        var tasks = await _flows.TimelineAsync(type, id);
        ViewBag.Names = await _flows.NamesAsync(tasks.SelectMany(t => new[] { t.Approver, t.EscalateTo }));
        return View(tasks);
    }
}
