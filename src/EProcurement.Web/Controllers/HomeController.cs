using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public record RoleTask(string Label, int Count, string Url, bool Alert);

public class HomeController : ProcControllerBase
{
    public HomeController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index()
    {
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var yearStart = new DateTime(today.Year, 1, 1);
        var vm = new DashboardViewModel();

        // Việc chờ tôi duyệt
        var dept = User.GetDepartment();
        var prQ = Db.PurchaseRequests.AsQueryable();
        if (User.IsAdmin()) vm.MyPendingApprovals = await prQ.CountAsync(p => p.Status == PrStatus.Submitted || p.Status == PrStatus.PendingDirector)
                                                     + await Db.PurchaseOrders.CountAsync(p => p.Status == PoStatus.PendingApproval)
                                                     + await Db.Rfqs.CountAsync(r => r.Status == RfqStatus.PendingApproval)
                                                     + await Db.DirectAwards.CountAsync(d => d.Status == DirectAwardStatus.PendingApproval)
                                                     + await Db.Tenders.CountAsync(t => t.Status == TenderStatus.PendingPlanApproval || t.Status == TenderStatus.PendingResultApproval)
                                                     + await Db.TenderComplaints.CountAsync(c => c.ResolvedAt == null && c.Tender!.Status == TenderStatus.Awarded);
        else if (User.IsInRole(AppRoles.Director)) vm.MyPendingApprovals = await prQ.CountAsync(p => p.Status == PrStatus.PendingDirector)
                                                     + await Db.PurchaseOrders.CountAsync(p => p.Status == PoStatus.PendingApproval)
                                                     + await Db.Rfqs.CountAsync(r => r.Status == RfqStatus.PendingApproval)
                                                     + await Db.DirectAwards.CountAsync(d => d.Status == DirectAwardStatus.PendingApproval)
                                                     + await Db.Tenders.CountAsync(t => t.Status == TenderStatus.PendingPlanApproval || t.Status == TenderStatus.PendingResultApproval)
                                                     + await Db.TenderComplaints.CountAsync(c => c.ResolvedAt == null && c.Tender!.Status == TenderStatus.Awarded);
        else if (User.IsInRole(AppRoles.Approver)) vm.MyPendingApprovals = await prQ.CountAsync(p => p.Status == PrStatus.Submitted && p.Department == dept && p.RequesterId != Me);

        vm.PrWaitingPurchase = await prQ.CountAsync(p => p.Status == PrStatus.Approved);
        vm.OpenRfqs = await Db.Rfqs.CountAsync(r => r.Status == RfqStatus.Open);

        // Chi tiêu = PO đã duyệt trở lên (không tính nháp / chờ duyệt / hủy)
        var pos = await Db.PurchaseOrders.Include(p => p.Vendor).Include(p => p.Lines).ThenInclude(l => l.Item!).ThenInclude(i => i.Category)
            .Where(p => p.Status >= PoStatus.Approved && p.Status != PoStatus.Cancelled).AsNoTracking().ToListAsync();
        vm.LatePos = pos.Count(p => p.IsLate);
        vm.SpendThisMonth = pos.Where(p => p.OrderDate >= monthStart).Sum(p => p.SubTotal);
        vm.SpendYtd = pos.Where(p => p.OrderDate >= yearStart).Sum(p => p.SubTotal);
        for (var i = 5; i >= 0; i--)
        {
            var m = monthStart.AddMonths(-i);
            vm.SpendByMonth.Add(($"T{m.Month}/{m:yy}", pos.Where(p => p.OrderDate >= m && p.OrderDate < m.AddMonths(1)).Sum(p => p.SubTotal)));
        }
        vm.SpendByCategory = pos.Where(p => p.OrderDate >= yearStart).SelectMany(p => p.Lines)
            .GroupBy(l => l.Item?.Category?.Name ?? "Khác").Select(g => (g.Key, g.Sum(l => l.Amount)))
            .OrderByDescending(x => x.Item2).ToList();
        vm.TopVendors = pos.Where(p => p.OrderDate >= yearStart && p.Vendor != null).GroupBy(p => p.Vendor!)
            .Select(g => (g.Key.Name, g.Sum(p => p.SubTotal), g.Key.Rating)).OrderByDescending(x => x.Item2).Take(5).ToList();

        // Tiết kiệm = dự toán PR – giá trị PO tương ứng
        var prIds = pos.Where(p => p.PurchaseRequestId != null).Select(p => p.PurchaseRequestId!.Value).Distinct().ToList();
        var prEstimates = await Db.PurchaseRequests.Where(p => prIds.Contains(p.Id)).SumAsync(p => p.EstimatedTotal);
        vm.Savings = prEstimates - pos.Where(p => p.PurchaseRequestId != null).Sum(p => p.SubTotal);

        vm.MyRequests = await Db.PurchaseRequests.Where(p => p.RequesterId == Me).OrderByDescending(p => p.CreatedAt).Take(6).ToListAsync();
        if (User.IsPurchasing() || User.IsInRole(AppRoles.Director))
            vm.OpenOrders = pos.Where(p => p.Status is PoStatus.Approved or PoStatus.Issued or PoStatus.PartiallyReceived)
                .OrderBy(p => p.DeliveryDate).Take(8).ToList();

        // Việc cần làm theo vai trò
        var tasks = new List<RoleTask>();
        void T(string label, int n, string url, bool alert = false) { if (n > 0) tasks.Add(new RoleTask(label, n, url, alert)); }
        if (User.IsPurchasing())
        {
            T("Đề nghị đã duyệt chờ mua hàng", vm.PrWaitingPurchase, "/PurchaseRequests?status=Approved");
            T("PO nháp chưa gửi", await Db.PurchaseOrders.CountAsync(p => p.Status == PoStatus.Draft), "/PurchaseOrders");
            T("PO quá hạn giao", vm.LatePos, "/PurchaseOrders?late=true", true);
            T("Phiếu kiểm tra chất lượng chờ thực hiện", await Db.QualityInspections.CountAsync(q => q.Status == InspectionStatus.Pending), "/QualityInspections?status=Pending");
            T("Khiếu nại NCC quá hạn phản hồi", await Db.VendorComplaints.CountAsync(c => c.Status == ComplaintStatus.Sent && c.ResponseDueDate < today), "/Complaints?status=Sent", true);
            T("Khiếu nại NCC đã phản hồi, chờ xử lý", await Db.VendorComplaints.CountAsync(c => c.Status == ComplaintStatus.Responded), "/Complaints?status=Responded");
            T("Biên bản nghiệm thu dịch vụ nháp", await Db.ServiceEntries.CountAsync(s => s.Status == ServiceEntryStatus.Draft), "/ServiceEntries?status=Draft");
            T("Phiếu trả hàng đang xử lý", await Db.VendorReturns.CountAsync(r => r.Status == ReturnStatus.Draft || r.Status == ReturnStatus.Sent), "/VendorReturns");
        }
        if (User.IsFinance())
        {
            T("Hóa đơn chờ đối chiếu", await Db.Invoices.CountAsync(i => i.Status == InvoiceStatus.Received), "/Invoices?status=Received");
            T("Hóa đơn lệch chờ xử lý", await Db.Invoices.CountAsync(i => i.Status == InvoiceStatus.Exception), "/Invoices?status=Exception", true);
            T("Đề nghị thanh toán đã duyệt, chờ chi", await Db.Payments.CountAsync(p => p.Status == PaymentStatus.Approved), "/Payments?status=Approved");
            T("Hóa đơn ghi có chờ xác nhận", await Db.VendorCreditNotes.CountAsync(c => c.Status == CreditNoteStatus.Received), "/CreditNotes");
        }
        if (User.IsAdmin() || User.IsInRole(AppRoles.Director))
        {
            T("Đề nghị chuyển ngân sách chờ duyệt", await Db.BudgetTransfers.CountAsync(t => t.Status == BudgetTransferStatus.Requested), "/Budgets/Transfers");
            T("Chứng từ chờ duyệt quá SLA", (await HttpContext.RequestServices.GetRequiredService<SlaService>().WaitingAsync((await HttpContext.RequestServices.GetRequiredService<SettingsStore>().WorkflowAsync(Settings)).SlaHours)).Count(w => w.Over), "/Sla", true);
        }
        T("Đề nghị mua hàng của tôi bị từ chối", await Db.PurchaseRequests.CountAsync(p => p.RequesterId == Me && p.Status == PrStatus.Rejected), "/PurchaseRequests?status=Rejected", true);
        ViewBag.RoleTasks = tasks;
        return View(vm);
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
