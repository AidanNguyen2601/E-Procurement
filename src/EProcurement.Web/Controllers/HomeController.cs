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

        // Chi tiêu = PO đã duyệt trở lên (không tính nháp / chờ duyệt / hủy). Mọi phép cộng làm ngay trong cơ sở dữ liệu:
        // trước đây nạp toàn bộ PO kèm dòng hàng, hàng hóa, nhóm hàng vào bộ nhớ nên chậm dần theo số năm dữ liệu.
        var spent = Db.PurchaseOrders.AsNoTracking().Where(p => p.Status >= PoStatus.Approved && p.Status != PoStatus.Cancelled);
        vm.LatePos = await Db.PurchaseOrders.CountAsync(p => (p.Status == PoStatus.Issued || p.Status == PoStatus.PartiallyReceived) && p.DeliveryDate < today);
        vm.SpendThisMonth = await spent.Where(p => p.OrderDate >= monthStart).SumAsync(p => (decimal?)p.SubTotal) ?? 0;
        vm.SpendYtd = await spent.Where(p => p.OrderDate >= yearStart).SumAsync(p => (decimal?)p.SubTotal) ?? 0;
        var firstMonth = monthStart.AddMonths(-5);
        var byMonth = await spent.Where(p => p.OrderDate >= firstMonth).GroupBy(p => new { p.OrderDate.Year, p.OrderDate.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Sum = g.Sum(p => p.SubTotal) }).ToListAsync();
        for (var i = 5; i >= 0; i--)
        {
            var m = monthStart.AddMonths(-i);
            vm.SpendByMonth.Add(($"T{m.Month}/{m:yy}", byMonth.Where(x => x.Year == m.Year && x.Month == m.Month).Sum(x => x.Sum)));
        }
        vm.SpendByCategory = (await Db.PurchaseOrderLines.AsNoTracking()
                .Where(l => l.PurchaseOrder!.Status >= PoStatus.Approved && l.PurchaseOrder.Status != PoStatus.Cancelled && l.PurchaseOrder.OrderDate >= yearStart)
                .GroupBy(l => l.Item!.Category!.Name).Select(g => new { Name = g.Key, Sum = g.Sum(l => l.Amount) }).ToListAsync())
            .GroupBy(x => x.Name ?? "Khác").Select(g => (g.Key, g.Sum(x => x.Sum))).OrderByDescending(x => x.Item2).ToList();
        var topVendors = await spent.Where(p => p.OrderDate >= yearStart && p.VendorId != null).GroupBy(p => p.VendorId!.Value)
            .Select(g => new { VendorId = g.Key, Sum = g.Sum(p => p.SubTotal) }).OrderByDescending(x => x.Sum).Take(5).ToListAsync();
        var vendorIds = topVendors.Select(x => x.VendorId).ToList();
        var vendorInfo = await Db.Vendors.AsNoTracking().Where(v => vendorIds.Contains(v.Id)).Select(v => new { v.Id, v.Name, v.Rating }).ToDictionaryAsync(v => v.Id);
        vm.TopVendors = topVendors.Where(x => vendorInfo.ContainsKey(x.VendorId)).Select(x => (vendorInfo[x.VendorId].Name, x.Sum, vendorInfo[x.VendorId].Rating)).ToList();

        // Tiết kiệm = dự toán PR – giá trị PO tương ứng
        var withPr = spent.Where(p => p.PurchaseRequestId != null);
        var prEstimates = await Db.PurchaseRequests.Where(r => withPr.Any(p => p.PurchaseRequestId == r.Id)).SumAsync(r => (decimal?)r.EstimatedTotal) ?? 0;
        vm.Savings = prEstimates - (await withPr.SumAsync(p => (decimal?)p.SubTotal) ?? 0);

        vm.MyRequests = await Db.PurchaseRequests.Where(p => p.RequesterId == Me).OrderByDescending(p => p.CreatedAt).Take(6).ToListAsync();
        if (User.IsPurchasing() || User.IsInRole(AppRoles.Director))
            vm.OpenOrders = await Db.PurchaseOrders.AsNoTracking().Include(p => p.Vendor).Where(p => p.Status == PoStatus.Approved || p.Status == PoStatus.Issued || p.Status == PoStatus.PartiallyReceived)
                .OrderBy(p => p.DeliveryDate).Take(8).ToListAsync();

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
