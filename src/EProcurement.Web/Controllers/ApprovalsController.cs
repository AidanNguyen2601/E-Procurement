using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Hộp thư chờ duyệt của người dùng hiện tại (PR + PO). Mọi vai trò mở được vì luồng cấu hình có thể giao cho bất kỳ ai; mỗi người chỉ thấy việc của mình.</summary>
[Authorize]
public class ApprovalsController : ProcControllerBase
{
    /// <summary>Mỗi nhóm chờ duyệt chỉ hiện tối đa ngần này mục (cũ nhất / ưu tiên nhất trước) để hộp thư luôn mở nhanh dù tồn đọng lớn</summary>
    public const int Cap = 200;
    /// <summary>Cảnh báo vượt ngân sách chỉ tính cho ngần này đề nghị đầu (mỗi đề nghị tốn vài truy vấn); các đề nghị còn lại vẫn được kiểm tra khi mở chi tiết / duyệt</summary>
    public const int BudgetFlagCap = 60;

    public ApprovalsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index()
    {
        var vm = new ApprovalInboxViewModel();
        var prQ = Db.PurchaseRequests.Include(p => p.Requester).Include(p => p.Lines).AsNoTracking();
        var flows = HttpContext.RequestServices.GetRequiredService<ApprovalFlowService>();
        var prFlow = await flows.PendingIdsAsync(User, DocType.PR); var poFlow = await flows.PendingIdsAsync(User, DocType.PO);
        ViewBag.PrSteps = await flows.StepTextAsync(DocType.PR, prFlow); ViewBag.PoSteps = await flows.StepTextAsync(DocType.PO, poFlow);
        vm.Requests = await ApprovalRules.PendingRequests(prQ, User, prFlow).OrderByDescending(p => p.Priority).ThenBy(p => p.SubmittedAt).Take(Cap).ToListAsync();
        vm.Requests = vm.Requests.OrderByDescending(p => p.Priority).ThenBy(p => p.SubmittedAt).ToList();
        var budgets = HttpContext.RequestServices.GetRequiredService<BudgetService>();
        var flags = new Dictionary<int, string>();
        if (!string.Equals(Settings.BudgetControl, "Off", StringComparison.OrdinalIgnoreCase))
            foreach (var p in vm.Requests.Take(BudgetFlagCap))
                if (BudgetService.Problem(await budgets.CheckAsync(p)) is string problem) flags[p.Id] = problem;
        ViewBag.BudgetFlags = flags;

        vm.Orders = await ApprovalRules.PendingOrders(Db.PurchaseOrders.Include(p => p.Vendor).Include(p => p.Buyer).Include(p => p.PurchaseRequest), Db, User, poFlow)
            .OrderBy(p => p.CreatedAt).Take(Cap).ToListAsync();
        if (User.IsAdmin() || User.IsInRole(AppRoles.Director))
            vm.PoChanges = await Db.PurchaseOrderChanges.AsNoTracking().Include(c => c.PurchaseOrder).ThenInclude(p => p!.Vendor).Include(c => c.RequestedBy)
                .Where(c => c.Status == PoChangeStatus.Pending).OrderBy(c => c.RequestedAt).Take(Cap).ToListAsync();
        if (User.IsAdmin() || User.IsInRole(AppRoles.Director))
            vm.Rfqs = await Db.Rfqs.Include(r => r.Awards).ThenInclude(a => a.Vendor).Include(r => r.ProposedVendor).Include(r => r.Buyer).Include(r => r.PurchaseRequest).Include(r => r.Vendors)
                .Where(r => r.Status == RfqStatus.PendingApproval).OrderBy(r => r.CreatedAt).Take(Cap).ToListAsync();
        // tờ trình chỉ định, KHLCNT, kế hoạch mua sắm: theo luồng cấu hình (người duyệt bước hiện tại) hoặc Giám đốc khi không có luồng
        var director = User.IsAdmin() || User.IsInRole(AppRoles.Director);
        var myId = Me;
        var daFlow = await flows.PendingIdsAsync(User, DocType.DirectAward);
        ViewBag.DaSteps = await flows.StepTextAsync(DocType.DirectAward, daFlow);
        vm.DirectAwards = await Db.DirectAwards.Include(d => d.Vendor).Include(d => d.Buyer).Include(d => d.PurchaseRequest)
            .Where(d => d.Status == DirectAwardStatus.PendingApproval && (d.BuyerId != myId || User.IsAdmin())
                && (daFlow.Contains(d.Id) || (director && !Db.ApprovalTasks.Any(t => t.DocumentType == DocType.DirectAward && t.DocumentId == d.Id && t.Status == ApprovalTaskStatus.Pending))))
            .OrderBy(d => d.SubmittedAt).Take(Cap).ToListAsync();
        if (User.IsAdmin() || User.IsInRole(AppRoles.Director))
        {
            var tenders = await Db.Tenders.Include(t => t.PurchaseRequest).Include(t => t.Buyer).Include(t => t.AwardedVendor).Include(t => t.Committee)
                .Where(t => t.Status == TenderStatus.PendingPlanApproval || t.Status == TenderStatus.PendingResultApproval).OrderBy(t => t.CreatedAt).Take(Cap).ToListAsync();
            vm.TenderPlans = tenders.Where(t => t.Status == TenderStatus.PendingPlanApproval).ToList();
            vm.TenderResults = tenders.Where(t => t.Status == TenderStatus.PendingResultApproval).ToList();
            vm.Complaints = await Db.TenderComplaints.Include(c => c.Tender).Include(c => c.Vendor)
                .Where(c => c.ResolvedAt == null && c.Tender!.Status == TenderStatus.Awarded).OrderBy(c => c.ReceivedAt).Take(Cap).ToListAsync();
        }

        var spFlow = await flows.PendingIdsAsync(User, DocType.SelectionPlan);
        ViewBag.SpSteps = await flows.StepTextAsync(DocType.SelectionPlan, spFlow);
        vm.SelectionPlans = await Db.SelectionPlans.Include(p => p.CreatedBy).Include(p => p.Packages)
            .Where(p => p.Status == SelectionPlanStatus.Submitted && (p.CreatedById != myId || User.IsAdmin())
                && (spFlow.Contains(p.Id) || (director && !Db.ApprovalTasks.Any(t => t.DocumentType == DocType.SelectionPlan && t.DocumentId == p.Id && t.Status == ApprovalTaskStatus.Pending))))
            .OrderBy(p => p.SubmittedAt).Take(Cap).ToListAsync();
        var plFlow = await flows.PendingIdsAsync(User, DocType.Plan);
        ViewBag.PlSteps = await flows.StepTextAsync(DocType.Plan, plFlow);
        vm.Plans = await Db.ProcurementPlans.AsNoTracking().Include(p => p.CreatedBy).Include(p => p.Lines)
            .Where(p => p.Status == PlanStatus.Submitted
                && (plFlow.Contains(p.Id) || (director && !Db.ApprovalTasks.Any(t => t.DocumentType == DocType.Plan && t.DocumentId == p.Id && t.Status == ApprovalTaskStatus.Pending))))
            .OrderBy(p => p.SubmittedAt).Take(Cap).ToListAsync();
        if (User.IsAdmin() || User.IsInRole(AppRoles.Director))
        {
            vm.Prequalifications = await Db.Prequalifications.Include(p => p.Category).Include(p => p.Applications)
                .Where(p => p.Status == PrequalificationStatus.PendingApproval).ToListAsync();
            vm.StandardPriceLists = await Db.StandardPriceLists.Include(p => p.Lines).Include(p => p.CreatedBy)
                .Where(p => p.Status == StandardPriceStatus.Submitted).OrderBy(p => p.SubmittedAt).Take(Cap).ToListAsync();
        }
        var payFlow = await flows.PendingIdsAsync(User, DocType.Payment);
        ViewBag.PaySteps = await flows.StepTextAsync(DocType.Payment, payFlow);
        vm.Payments = await Db.Payments.AsNoTracking().Include(p => p.Vendor).Include(p => p.RequestedBy)
            .Where(p => p.Status == PaymentStatus.Requested && p.RequestedById != myId
                && (payFlow.Contains(p.Id) || (director && !Db.ApprovalTasks.Any(t => t.DocumentType == DocType.Payment && t.DocumentId == p.Id && t.Status == ApprovalTaskStatus.Pending))))
            .OrderBy(p => p.RequestedAt).Take(Cap).ToListAsync();
        vm.Appraisals = await Db.TenderAppraisals.Include(a => a.Tender)
            .Where(a => a.AppraiserId == Me && !a.IsVoid && a.CompletedAt == null && a.Tender!.Status == TenderStatus.PendingResultApproval).ToListAsync();

        // phiếu cấp phát: trưởng bộ phận duyệt phiếu của phòng mình, Giám đốc / quản trị duyệt mọi phiếu; không ai thấy phiếu của chính mình
        if (User.IsAdmin() || User.IsInRole(AppRoles.Director) || User.IsInRole(AppRoles.Approver))
        {
            var me = Me; var dept = User.GetDepartment(); var any = User.IsAdmin() || User.IsInRole(AppRoles.Director);
            ViewBag.StockRequests = await Db.StockRequests.AsNoTracking().Include(r => r.Requester).Include(r => r.Warehouse).Include(r => r.Lines)
                .Where(r => r.Status == StockRequestStatus.Pending && r.RequesterId != me && (any || r.Department == dept)).OrderBy(r => r.Id).Take(Cap).ToListAsync();
        }
        ViewBag.PrThreshold = await Matrix.PrDirectorAsync(User.GetDepartment());
        ViewBag.Capped = new[] { vm.Requests.Count, vm.Orders.Count, vm.Rfqs.Count, vm.DirectAwards.Count, vm.TenderPlans.Count, vm.TenderResults.Count, vm.Complaints.Count, vm.SelectionPlans.Count, vm.Plans.Count, vm.Payments.Count }.Any(n => n >= Cap);
        return View(vm);
    }
}
