using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>
/// Đề nghị mua hàng (PR). Luồng: Nháp → Gửi duyệt → Trưởng bộ phận duyệt
/// → (nếu vượt ngưỡng) Giám đốc duyệt → Đã duyệt → Mua hàng xử lý (RFQ / PO) → Hoàn tất.
/// </summary>
public partial class PurchaseRequestsController : ProcControllerBase
{
    public PurchaseRequestsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    /// <param name="scope">mine | dept | all | approved</param>
    public async Task<IActionResult> Index(string? scope, PrStatus? status, string? keyword, int page = 1, int? year = null, DateTime? from = null, DateTime? to = null, string? department = null, PrPriority? priority = null, int? pageSize = null, bool export = false)
    {
        var range = DateFilter.Resolve(year, from, to);
        var q = Db.PurchaseRequests.Include(p => p.Requester).AsNoTracking().Between(p => p.RequestDate, range);
        if (!string.IsNullOrWhiteSpace(department)) q = q.Where(p => p.Department == department);
        if (priority.HasValue) q = q.Where(p => p.Priority == priority);
        var seesAll = User.IsPurchasing() || User.IsInRole(AppRoles.Director);
        var isApprover = User.IsInRole(AppRoles.Approver);
        scope ??= seesAll ? "all" : isApprover ? "dept" : "mine";
        var dept = User.GetDepartment();
        q = scope switch
        {
            "all" when seesAll => q,
            "approved" when seesAll => q.Where(p => p.Status == PrStatus.Approved || p.Status == PrStatus.Processing),
            "dept" when isApprover || seesAll => q.Where(p => p.Department == dept),
            _ => q.Where(p => p.RequesterId == Me)
        };
        if (status.HasValue) q = q.Where(p => p.Status == status);
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(p => p.Number.Contains(keyword) || p.Title.Contains(keyword));

        if (export)
        {
            // Xuất toàn bộ kết quả lọc (không chỉ trang đang xem), tối đa 20.000 dòng
            var all = await q.OrderByDescending(p => p.CreatedAt).Take(20_000).ToListAsync();
            var t = new Infrastructure.Reporting.ReportTable
            {
                Title = "Đề nghị mua hàng",
                Columns = { new("Số PR"), new("Nội dung"), new("Người đề nghị"), new("Phòng ban"), new("Ngày đề nghị", Infrastructure.Reporting.ColumnKind.Date), new("Cần hàng", Infrastructure.Reporting.ColumnKind.Date),
                            new("Mức độ"), new("Dự toán (VND)", Infrastructure.Reporting.ColumnKind.Money), new("Trạng thái") },
                Rows = all.Select(p => new object?[] { p.Number, p.Title, p.Requester?.FullName, p.Department, p.RequestDate, p.NeededDate, p.Priority.GetDisplayName(), p.EstimatedTotal, p.Status.GetDisplayName() }).ToList(),
                Totals = new object?[] { "Tổng cộng", null, null, null, null, null, null, all.Sum(p => p.EstimatedTotal), null }
            };
            var bytes = Infrastructure.Reporting.XlsxWriter.Write("Đề nghị mua hàng", $"{DateTime.Now:dd/MM/yyyy HH:mm} · {all.Count} {I18n.T("dòng")}", new[] { t });
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"de-nghi-mua-hang-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
        }
        var size = PageSizes.Resolve(HttpContext, pageSize, 15);
        var total = await q.CountAsync();
        page = PageSizes.ClampPage(page, total, size);
        var items = await q.OrderByDescending(p => p.CreatedAt).Skip((page - 1) * size).Take(size).ToListAsync();
        ViewBag.Scope = scope; ViewBag.Status = status; ViewBag.Keyword = keyword; ViewBag.Range = range; ViewBag.Department = department; ViewBag.Priority = priority;
        ViewBag.Departments = await Db.PurchaseRequests.AsNoTracking().Select(p => p.Department).Distinct().OrderBy(d => d).ToListAsync();
        ViewBag.SeesAll = seesAll; ViewBag.IsApprover = isApprover;
        return View(new PagedList<PurchaseRequest>(items, total, page, size));
    }

    public async Task<IActionResult> Details(int id)
    {
        var pr = await Db.PurchaseRequests.Include(p => p.Requester).Include(p => p.Lines).AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (pr == null) return NotFound();
        if (!CanViewPr(pr) && !await ApprovalFlowService.IsApproverOfAsync(Db, User, DocType.PR, id)) return Forbid();
        pr.Lines = pr.Lines.OrderBy(l => l.SortOrder).ToList();
        ViewBag.History = await HistoryAsync(DocType.PR, id);
        if (!string.Equals(Settings.BudgetControl, "Off", StringComparison.OrdinalIgnoreCase) && pr.Status is PrStatus.Draft or PrStatus.Submitted or PrStatus.PendingDirector or PrStatus.InApproval or PrStatus.Approved)
        {
            ViewBag.Budget = await HttpContext.RequestServices.GetRequiredService<BudgetService>().CheckAsync(pr);
            ViewBag.BudgetMode = Settings.BudgetControl;
        }
        // Đối chiếu kế hoạch mua sắm năm đã duyệt của phòng ban
        var plan = await Db.ProcurementPlans.AsNoTracking().Include(p => p.Lines)
            .FirstOrDefaultAsync(p => p.Year == pr.RequestDate.Year && p.Department == pr.Department && p.Status == PlanStatus.Approved);
        if (plan != null && !plan.Lines.Any(l => l.PurchaseRequestId == pr.Id))
            ViewBag.OutOfPlan = pr.Lines.Where(l => !plan.Lines.Any(p => (l.ItemId.HasValue && p.ItemId == l.ItemId) || string.Equals(p.Description.Trim(), l.Description.Trim(), StringComparison.OrdinalIgnoreCase)))
                .Select(l => l.Description).ToList();
        // Hồ sơ của PR, hoặc của gói chứa PR (gói nhiều PR: hồ sơ gắn PR đầu tiên)
        var pkgId = pr.PackageId;
        ViewBag.Rfqs = await Db.Rfqs.Where(r => r.PurchaseRequestId == id || (pkgId != null && r.PackageId == pkgId)).ToListAsync();
        ViewBag.Orders = await Db.PurchaseOrders.Include(p => p.Vendor).Where(p => p.PurchaseRequestId == id || (pkgId != null && p.PackageId == pkgId)).ToListAsync();
        ViewBag.DirectAwards = await Db.DirectAwards.Include(d => d.Vendor).Where(d => d.PurchaseRequestId == id || (pkgId != null && d.PackageId == pkgId)).ToListAsync();
        ViewBag.Tenders = await Db.Tenders.Include(t => t.AwardedVendor).Where(t => t.PurchaseRequestId == id || (pkgId != null && t.PackageId == pkgId)).ToListAsync();
        ViewBag.Package = pkgId == null ? null : await Db.ProcurementPackages.AsNoTracking().Include(p => p.SelectionPlan).Include(p => p.PurchaseRequests).FirstOrDefaultAsync(p => p.Id == pkgId);
        ViewBag.CanApprove = await Flows.CanDecideRequestAsync(pr, User);
        ViewBag.HasFlow = await Db.ApprovalTasks.AnyAsync(t => t.DocumentType == DocType.PR && t.DocumentId == id);
        ViewBag.Threshold = await Matrix.PrDirectorAsync(pr.Department);
        ViewBag.Attachments = await AttachmentPanelAsync(DocType.PR, id, AttachmentRules.CanEditPr(pr, Me));
        return View(pr);
    }

    /// <param name="copyFrom">Sao chép nội dung từ đề nghị cũ</param>
    public async Task<IActionResult> Create(int? copyFrom = null)
    {
        await LoadItemsJsonAsync();
        if (copyFrom.HasValue)
        {
            if (await CopyFormAsync(copyFrom.Value) is { } copy) return View("Form", copy);
            TempData["Error"] = I18n.T("Không sao chép được đề nghị này.");
            return RedirectToAction(nameof(Index));
        }
        var vm = new PrFormViewModel { Number = "(tự sinh khi lưu)" };
        vm.Lines.Add(new LineInput());
        return View("Form", vm);
    }

    public async Task<IActionResult> Edit(int id)
    {
        var pr = await Db.PurchaseRequests.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id);
        if (pr == null) return NotFound();
        if (pr.RequesterId != Me || pr.Status is not (PrStatus.Draft or PrStatus.Rejected))
        {
            TempData["Error"] = I18n.T("Chỉ người đề nghị được sửa PR ở trạng thái Nháp hoặc Bị từ chối.");
            return RedirectToAction(nameof(Details), new { id });
        }
        await LoadItemsJsonAsync();
        ViewData["RowVersion"] = Concurrency.Token(pr);
        return View("Form", new PrFormViewModel
        {
            Id = pr.Id, Number = pr.Number, Title = pr.Title, NeededDate = pr.NeededDate, Priority = pr.Priority, Purpose = pr.Purpose,
            Lines = pr.Lines.OrderBy(l => l.SortOrder).Select(l => new LineInput
                { ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, Price = l.EstimatedPrice }).ToList()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(64 * 1024 * 1024)]
    public async Task<IActionResult> Save(PrFormViewModel vm, bool submit = false, List<IFormFile>? files = null)
    {
        vm.Lines = CleanLines(vm.Lines);
        files = files?.Where(f => f.Length > 0).ToList() ?? new();
        if (files.Count > AttachmentRules.MaxFilesPerRequest) ModelState.AddModelError(string.Empty, I18n.T("Mỗi lần đính kèm tối đa {0} tệp.", AttachmentRules.MaxFilesPerRequest));
        foreach (var f in files)
            if (AttachmentRules.Problem(f, Settings.MaxAttachmentMb) is string fe) ModelState.AddModelError(string.Empty, $"{f.FileName}: {fe}");
        if (vm.NeededDate < DateTime.Today) ModelState.AddModelError(nameof(vm.NeededDate), I18n.T("Ngày cần hàng không được ở quá khứ"));
        if (!ModelState.IsValid)
        {
            if (vm.Lines.Count == 0) vm.Lines.Add(new LineInput());
            await LoadItemsJsonAsync();
            return View("Form", vm);
        }

        PurchaseRequest pr;
        if (vm.Id == 0)
        {
            pr = new PurchaseRequest
            {
                Number = await DocNumbers.NextAsync(Db.PurchaseRequests.Select(p => p.Number), "PR"),
                RequesterId = Me, Department = User.GetDepartment(), RequestDate = DateTime.Today, CreatedAt = DateTime.Now
            };
            Db.PurchaseRequests.Add(pr);
        }
        else
        {
            pr = await Db.PurchaseRequests.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == vm.Id) ?? throw new InvalidOperationException();
            if (pr.RequesterId != Me || pr.Status is not (PrStatus.Draft or PrStatus.Rejected)) return Forbid();
            Db.PurchaseRequestLines.RemoveRange(pr.Lines);
            pr.Lines.Clear();
            pr.Status = PrStatus.Draft;
        }
        pr.Title = vm.Title; pr.NeededDate = vm.NeededDate; pr.Priority = vm.Priority; pr.Purpose = vm.Purpose;
        var s = 1;
        foreach (var l in vm.Lines)
            pr.Lines.Add(new PurchaseRequestLine { ItemId = l.ItemId, Description = l.Description.Trim(), Unit = l.Unit, Quantity = l.Quantity, EstimatedPrice = l.Price, SortOrder = s++ });
        pr.Recalculate();
        await Db.SaveChangesAsync();
        if (files.Count > 0)
        {
            foreach (var f in files) Db.Attachments.Add(await AttachmentRules.BuildAsync(DocType.PR, pr.Id, f, null, Me));
            Log(DocType.PR, pr.Id, "Đính kèm file", string.Join(", ", files.Select(f => Path.GetFileName(f.FileName))));
            await Db.SaveChangesAsync();
        }

        if (submit) return await DoSubmit(pr);
        TempData["Success"] = I18n.T("Đã lưu nháp {0}.", pr.Number);
        return RedirectToAction(nameof(Details), new { id = pr.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int id)
    {
        var pr = await Db.PurchaseRequests.FindAsync(id);
        if (pr == null) return NotFound();
        if (pr.RequesterId != Me || pr.Status != PrStatus.Draft) return Forbid();
        return await DoSubmit(pr);
    }

    /// <summary>Kiểm tra ngân sách theo chế độ cấu hình: trả về thông điệp vượt / thiếu ngân sách (null = ổn hoặc đã tắt kiểm soát)</summary>
    private Task<string?> BudgetProblemAsync(PurchaseRequest pr) => Decisions.BudgetProblemAsync(pr);

    private bool BudgetBlocks => Decisions.BudgetBlocks;

    private ApprovalDecisions Decisions => HttpContext.RequestServices.GetRequiredService<ApprovalDecisions>();

    private async Task<IActionResult> DoSubmit(PurchaseRequest pr)
    {
        var budget = await BudgetProblemAsync(pr);
        if (budget != null && BudgetBlocks)
        {
            TempData["Error"] = I18n.T("Không gửi duyệt được – vượt / chưa có ngân sách: ") + budget;
            return RedirectToAction(nameof(Details), new { id = pr.Id });
        }
        pr.SubmittedAt = DateTime.Now;
        Log(DocType.PR, pr.Id, "Gửi duyệt", budget == null ? null : "Cảnh báo ngân sách: " + budget);
        // Luồng duyệt do Quản trị cấu hình; không có luồng khớp thì theo quy tắc mặc định bên dưới
        if (!Db.Entry(pr).Collection(p => p.Lines).IsLoaded) await Db.Entry(pr).Collection(p => p.Lines).LoadAsync();
        if (await Flows.StartAsync(DocType.PR, pr.Id, pr.CompanyId, pr.RequesterId, pr.Department, await Flows.CategoriesAsync(pr.Lines.Select(l => l.ItemId)), pr.EstimatedTotal) is { } flow)
        {
            pr.Status = flow.Completed ? PrStatus.Approved : PrStatus.InApproval;
            foreach (var (action, note) in flow.Logs) Log(DocType.PR, pr.Id, action, note);
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã gửi {0} theo luồng \"{1}\" – {2}.", pr.Number, flow.FlowName, pr.Status.GetDisplayName());
            return RedirectToAction(nameof(Details), new { id = pr.Id });
        }
        // Người đề nghị là Trưởng bộ phận → bỏ qua cấp 1; là Giám đốc / Quản trị → duyệt luôn
        if (User.IsInRole(AppRoles.Director) || User.IsAdmin())
        {
            pr.Status = PrStatus.Approved;
            Log(DocType.PR, pr.Id, "Tự động duyệt (người đề nghị là Ban Giám đốc / Quản trị)");
        }
        else if (User.IsInRole(AppRoles.Approver))
        {
            pr.Status = pr.EstimatedTotal > await Matrix.PrDirectorAsync(pr.Department) ? PrStatus.PendingDirector : PrStatus.Approved;
            Log(DocType.PR, pr.Id, "Tự động duyệt cấp trưởng bộ phận (người đề nghị là trưởng bộ phận)");
        }
        else pr.Status = PrStatus.Submitted;
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã gửi {0} – {1}.", pr.Number, pr.Status.GetDisplayName());
        return RedirectToAction(nameof(Details), new { id = pr.Id });
    }

    /// <summary>Duyệt / từ chối (cấp trưởng bộ phận hoặc Giám đốc tùy trạng thái)</summary>
    [HttpPost, ValidateAntiForgeryToken]
    [RequireSignature(DocType.PR)]
    public async Task<IActionResult> Decide(int id, bool approve, string? comment, string? returnUrl)
    {
        var pr = await Db.PurchaseRequests.FindAsync(id);
        if (pr == null) return NotFound();
        if (!await Flows.CanDecideRequestAsync(pr, User)) return Forbid();
        var decision = await Decisions.RequestAsync(pr, User, approve, comment);
        if (!decision.Ok)
        {
            TempData["Error"] = decision.Error;
            return RedirectToAction(nameof(Details), new { id });
        }
        Log(DocType.PR, id, decision.Action, decision.Comment);
        await Db.SaveChangesAsync();
        TempData["Success"] = $"{pr.Number}: {pr.Status.GetDisplayName()}.";
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? comment)
    {
        var pr = await Db.PurchaseRequests.FindAsync(id);
        if (pr == null) return NotFound();
        var allowed = (pr.RequesterId == Me && pr.Status is PrStatus.Draft or PrStatus.Submitted or PrStatus.InApproval or PrStatus.Rejected)
                      || (User.IsPurchasing() && pr.Status is PrStatus.Approved);
        if (!allowed) return Forbid();
        if (pr.PackageId.HasValue)
        {
            // Chỉ rút khỏi gói khi gói còn nháp; gói đã trình / duyệt thì hủy gói (hoặc trả lại KHLCNT) trước
            var pkg = await Db.ProcurementPackages.FirstAsync(p => p.Id == pr.PackageId);
            if (pkg.Status != PackageStatus.Draft) { TempData["Error"] = I18n.T("Đề nghị thuộc gói {0} ({1}) – hủy gói trước khi hủy đề nghị.", pkg.Number, pkg.Status.GetDisplayName()); return RedirectToAction(nameof(Details), new { id }); }
            Log(DocType.Package, pkg.Id, $"Rút {pr.Number} khỏi gói – đề nghị bị hủy", comment);
            pr.PackageId = null; pr.Method = null; pr.MethodReason = null;
        }
        pr.Status = PrStatus.Cancelled;
        await Flows.CancelAsync(DocType.PR, id);
        Log(DocType.PR, id, "Hủy đề nghị", comment);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã hủy {0}.", pr.Number);
        return RedirectToAction(nameof(Details), new { id });
    }

    private ApprovalFlowService Flows => HttpContext.RequestServices.GetRequiredService<ApprovalFlowService>();
}
