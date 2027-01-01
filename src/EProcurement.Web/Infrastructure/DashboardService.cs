using System.Security.Claims;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Infrastructure;

/// <summary>Số liệu một ô chỉ số</summary>
public record StatData(string Value, string? Css = null, string? LinkText = null, string? Url = null);

/// <summary>Một widget kèm dữ liệu đã tải để hiển thị (Data = null khi lỗi / chưa cấu hình, Message nêu lý do)</summary>
public record WidgetView(WidgetItem Item, WidgetType Type, object? Data, string? Message = null);

/// <summary>Đọc / ghi bố cục Dashboard và tải dữ liệu cho từng widget (chỉ truy vấn cho widget đang hiển thị)</summary>
public class DashboardService
{
    private readonly EProcDbContext _db;
    private readonly SettingsStore _store;
    private readonly SlaService _sla;
    private readonly ProcurementSettings _settings;
    private readonly ILogger<DashboardService> _log;
    public DashboardService(EProcDbContext db, SettingsStore store, SlaService sla, IOptions<ProcurementSettings> s, ILogger<DashboardService> log)
    { _db = db; _store = store; _sla = sla; _settings = s.Value; _log = log; }

    public static bool CanSee(WidgetType t, ClaimsPrincipal u) => t.Roles == null || t.Roles.Any(u.IsInRole);

    // ------------------------------------------------------------------ bố cục
    /// <summary>Bố cục áp dụng, company = pháp nhân đang chọn (0 = xem hợp nhất):
    /// riêng của người dùng tại pháp nhân → riêng dùng chung → vai trò tại pháp nhân → vai trò dùng chung → mặc định hệ thống</summary>
    public async Task<(List<WidgetItem> Items, string Source, int Company)> LayoutAsync(int userId, string role, int company)
    {
        var mine = Pick(await _db.DashboardLayouts.AsNoTracking().Where(l => l.UserId == userId && (l.CompanyId == company || l.CompanyId == 0)).ToListAsync(), company);
        return mine != null ? (mine.Value.Items, "user", mine.Value.Company) : await RoleLayoutAsync(role, company);
    }

    public async Task<(List<WidgetItem> Items, string Source, int Company)> RoleLayoutAsync(string role, int company)
    {
        var byRole = Pick(await _db.DashboardLayouts.AsNoTracking().Where(l => l.Role == role && (l.CompanyId == company || l.CompanyId == 0)).ToListAsync(), company);
        return byRole != null ? (byRole.Value.Items, "role", byRole.Value.Company) : (Dashboards.SystemDefault(role), "system", 0);
    }

    /// <summary>Ưu tiên bản của đúng pháp nhân; bản hỏng thì bỏ qua để rơi về bản kế tiếp</summary>
    private static (List<WidgetItem> Items, int Company)? Pick(List<DashboardLayout> rows, int company)
    {
        foreach (var r in rows.OrderByDescending(r => r.CompanyId == company))
            if (Dashboards.Parse(r.Json) is { } items) return (items, r.CompanyId);
        return null;
    }

    public async Task SaveAsync(int? userId, string? role, List<WidgetItem> items, int byId, int company)
    {
        var row = await _db.DashboardLayouts.FirstOrDefaultAsync(l => l.CompanyId == company && (userId != null ? l.UserId == userId : l.Role == role));
        if (row == null) { row = new DashboardLayout { UserId = userId, Role = userId != null ? null : role, CompanyId = company }; _db.DashboardLayouts.Add(row); }
        row.Json = Dashboards.Serialize(items); row.UpdatedAt = DateTime.Now; row.UpdatedById = byId;
        await _db.SaveChangesAsync();
    }

    public async Task<bool> DeleteAsync(int? userId, string? role, int company)
    {
        var rows = await _db.DashboardLayouts.Where(l => l.CompanyId == company && (userId != null ? l.UserId == userId : l.Role == role)).ToListAsync();
        _db.DashboardLayouts.RemoveRange(rows);
        await _db.SaveChangesAsync();
        return rows.Count > 0;
    }

    private IQueryable<DashboardLayout> PersonalOfRole(string role) =>
        _db.DashboardLayouts.Where(l => l.UserId != null && _db.Users.Any(u => u.Id == l.UserId && u.Role == role));

    /// <summary>Số người thuộc vai trò đang dùng bố cục riêng</summary>
    public Task<int> CustomisedCountAsync(string role) => PersonalOfRole(role).Select(l => l.UserId).Distinct().CountAsync();

    /// <summary>
    /// Đưa mặc định vai trò vừa lưu tới cả người đã tự tùy chỉnh. company = 0: xóa mọi bố cục riêng của họ.
    /// company != 0: chỉ đụng tới pháp nhân đó – bố cục dùng chung của họ (cho các pháp nhân khác) được giữ,
    /// nên người có bản dùng chung phải được ghi một bản riêng cho pháp nhân này. Trả về số người bị ảnh hưởng.
    /// </summary>
    public async Task<int> ApplyToRoleUsersAsync(string role, List<WidgetItem> items, int byId, int company)
    {
        var rows = await PersonalOfRole(role).ToListAsync();
        var affected = 0;
        foreach (var user in rows.GroupBy(l => l.UserId!.Value))
        {
            if (company == 0) { _db.DashboardLayouts.RemoveRange(user); affected++; continue; }
            var own = user.FirstOrDefault(l => l.CompanyId == company);
            if (user.Any(l => l.CompanyId == 0))
            {
                if (own == null) { own = new DashboardLayout { UserId = user.Key, CompanyId = company }; _db.DashboardLayouts.Add(own); }
                own.Json = Dashboards.Serialize(items); own.UpdatedAt = DateTime.Now; own.UpdatedById = byId; affected++;
            }
            else if (own != null) { _db.DashboardLayouts.Remove(own); affected++; }
        }
        await _db.SaveChangesAsync();
        return affected;
    }

    /// <summary>Báo cáo động người dùng được dùng trong widget: của mình hoặc được chia sẻ (sharedOnly: bố cục theo vai trò chỉ dùng báo cáo chia sẻ)</summary>
    public async Task<List<(int Id, string Name)>> ReportsAsync(int userId, bool sharedOnly = false) =>
        (await _db.ReportDefinitions.AsNoTracking().Where(r => r.IsShared || (!sharedOnly && r.OwnerId == userId)).OrderBy(r => r.Name).Select(r => new { r.Id, r.Name }).ToListAsync())
        .Select(r => (r.Id, r.Name)).ToList();

    // ------------------------------------------------------------------ dữ liệu
    private IQueryable<PurchaseOrder> Spent => _db.PurchaseOrders.AsNoTracking().Where(p => p.Status >= PoStatus.Approved && p.Status != PoStatus.Cancelled);
    private static DateTime MonthStart => new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private static DateTime YearStart => new(DateTime.Today.Year, 1, 1);

    public async Task<WidgetView> ViewAsync(WidgetItem w, ClaimsPrincipal user)
    {
        var t = Dashboards.Type(w.Type)!;
        try
        {
            if (w.Type == Dashboards.ReportKey) return await ReportAsync(w, t, user);
            object data = w.Type switch
            {
                "tasks" => await TasksAsync(user),
                "kpi-approvals" => await ApprovalsAsync(user),
                "kpi-pr-waiting" => new StatData((await _db.PurchaseRequests.CountAsync(p => p.Status == PrStatus.Approved)).ToString("N0"), null, "Xem danh sách →", "/PurchaseRequests?scope=approved"),
                "kpi-open-rfq" => new StatData((await _db.Rfqs.CountAsync(r => r.Status == RfqStatus.Open)).ToString("N0"), null, "Xem RFQ →", "/Rfqs?status=Open"),
                "kpi-late-po" => await LatePoStatAsync(),
                "kpi-invoice-overdue" => await OverdueInvoiceAsync(),
                "kpi-stock-value" => new StatData((await StockValuation.LoadAsync(_db)).TotalValue.ToShortMoney(), null, "Xem tồn kho →", "/Inventory"),
                "kpi-stock-shortage" => await CountStat((await WarehouseReorders.LoadAsync(_db)).Count, "Xem kho thiếu →", "/Inventory/Shortages"),
                "kpi-lot-expiry" => await CountStat((await LotStock.LoadAsync(_db)).Count(l => l.Expiry != null && l.Expiry <= DateTime.Today.AddDays(30)), "Xem lô sắp hết hạn →", "/Inventory/Expiry?days=30"),
                "kpi-stock-requests" => await CountStat(await _db.StockRequests.CountAsync(r => r.Status == StockRequestStatus.Approved), "Xem phiếu chờ xuất →", "/StockRequests?status=Approved"),
                "kpi-spend-month" => new StatData((await Spent.Where(p => p.OrderDate >= MonthStart).SumAsync(p => (decimal?)p.SubTotal) ?? 0).ToShortMoney()),
                "kpi-spend-ytd" => new StatData((await Spent.Where(p => p.OrderDate >= YearStart).SumAsync(p => (decimal?)p.SubTotal) ?? 0).ToShortMoney()),
                "kpi-savings" => await SavingsAsync(),
                "spend-trend" => await TrendAsync(w.PInt("months", 6)),
                "spend-category" => await CategoryAsync(w.PInt("rows", 8)),
                "top-vendors" => await TopVendorsAsync(w.PInt("rows", 5)),
                "my-requests" => await MyRequestsAsync(user.GetUserId(), w.PInt("rows", 6)),
                "open-orders" => await _db.PurchaseOrders.AsNoTracking().Include(p => p.Vendor).Where(p => p.Status == PoStatus.Approved || p.Status == PoStatus.Issued || p.Status == PoStatus.PartiallyReceived)
                    .OrderBy(p => p.DeliveryDate).Take(w.PInt("rows", 8)).ToListAsync(),
                _ => throw new InvalidOperationException("Widget chưa có dữ liệu: " + w.Type)
            };
            return new WidgetView(w, t, data);
        }
        catch (Exception ex)
        {
            // một widget hỏng không được làm sập cả Dashboard
            _log.LogError(ex, "Không tải được widget {Widget}", w.Type);
            return new WidgetView(w, t, null, "Không tải được dữ liệu cho ô này.");
        }
    }

    private async Task<WidgetView> ReportAsync(WidgetItem w, WidgetType t, ClaimsPrincipal user)
    {
        var id = w.PInt("report", 0);
        if (id == 0) return new WidgetView(w, t, null, "Chưa chọn báo cáo – bấm «Tùy chỉnh» để chọn.");
        var uid = user.GetUserId();
        var def = await _db.ReportDefinitions.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && (r.IsShared || r.OwnerId == uid));
        var design = def == null ? null : DynamicReports.ParseJson(def.DesignJson);
        if (def == null || design == null) return new WidgetView(w, t, null, "Báo cáo không còn tồn tại hoặc không được chia sẻ cho bạn.");
        var view = w.P("view");
        design.Top = Math.Min(design.Top, w.PInt("rows", 10));
        var sets = await CustomReportFields.DatasetsAsync(_db);
        if (DynamicReports.Validate(design, sets).Count > 0) return new WidgetView(w, t, null, "Thiết kế báo cáo không còn hợp lệ – mở trong Báo cáo động để sửa.");
        var r = await DynamicReports.RunAsync(_db.Database.GetDbConnection(), design, _db.RawSqlCompanyId, sets);
        var table = new ReportTable { Title = w.Title ?? def.Name, Columns = r.Columns, Rows = r.Rows };
        if (view is "bar" or "column")
        {
            // biểu đồ: nhãn = cột chữ / ngày đầu tiên, giá trị = cột số đầu tiên
            var value = r.Columns.FindIndex(c => c.Kind is ColumnKind.Money or ColumnKind.Number or ColumnKind.Percent or ColumnKind.Days);
            var label = r.Columns.FindIndex(c => c.Kind is ColumnKind.Text or ColumnKind.Date);
            if (value >= 0 && label >= 0) { table.Chart = view == "bar" ? ChartKind.Bar : ChartKind.Column; table.ChartLabel = label; table.ChartValue = value; }
            else table.Note = "Báo cáo này không có đủ một cột nhãn và một cột số để vẽ biểu đồ.";
        }
        return new WidgetView(w, t, table);
    }

    private async Task<StatData> ApprovalsAsync(ClaimsPrincipal u)
    {
        var n = 0; var flows = new ApprovalFlowService(_db);
        var prFlow = await flows.PendingIdsAsync(u, DocType.PR); var poFlow = await flows.PendingIdsAsync(u, DocType.PO);
        // các chứng từ khác đi theo luồng cấu hình (thanh toán, tờ trình chỉ định, kế hoạch…): việc đang chờ chính người này
        foreach (var t in ApprovalFlowRules.DocTypes.Where(t => t is not (DocType.PR or DocType.PO))) n += (await flows.PendingIdsAsync(u, t)).Count;
        if (u.IsAdmin() || u.IsInRole(AppRoles.Director))
        {
            n += await ApprovalRules.PendingRequests(_db.PurchaseRequests, u, prFlow).CountAsync()
                + await ApprovalRules.PendingOrders(_db.PurchaseOrders, _db, u, poFlow).CountAsync()
                + await _db.PurchaseOrderChanges.CountAsync(c => c.Status == PoChangeStatus.Pending)
                + await _db.Rfqs.CountAsync(r => r.Status == RfqStatus.PendingApproval)
                + await _db.DirectAwards.CountAsync(d => d.Status == DirectAwardStatus.PendingApproval && !_db.ApprovalTasks.Any(t => t.DocumentType == DocType.DirectAward && t.DocumentId == d.Id && t.Status == ApprovalTaskStatus.Pending))
                + await _db.Tenders.CountAsync(t => t.Status == TenderStatus.PendingPlanApproval || t.Status == TenderStatus.PendingResultApproval)
                + await _db.TenderComplaints.CountAsync(c => c.ResolvedAt == null && c.Tender!.Status == TenderStatus.Awarded);
        }
        else if (u.IsInRole(AppRoles.Approver))
        {
            n += await ApprovalRules.PendingRequests(_db.PurchaseRequests, u, prFlow).CountAsync() + await ApprovalRules.PendingOrders(_db.PurchaseOrders, _db, u, poFlow).CountAsync();
        }
        return new StatData(n.ToString("N0"), n > 0 ? "text-warning" : null, "Mở hộp duyệt →", "/Approvals");
    }

    private Task<int> LatePoCountAsync() => _db.PurchaseOrders.CountAsync(p => (p.Status == PoStatus.Issued || p.Status == PoStatus.PartiallyReceived) && p.DeliveryDate < DateTime.Today);
    private async Task<StatData> LatePoStatAsync() { var n = await LatePoCountAsync(); return new StatData(n.ToString("N0"), n > 0 ? "text-danger" : null, "Xem PO trễ →", "/PurchaseOrders?late=true"); }

    private static Task<StatData> CountStat(int n, string link, string url) => Task.FromResult(new StatData(n.ToString("N0"), n > 0 ? "text-danger" : null, link, url));

    private async Task<StatData> OverdueInvoiceAsync()
    {
        var sum = await _db.Invoices.Where(i => i.Status != InvoiceStatus.Paid && i.Status != InvoiceStatus.Rejected && i.DueDate < DateTime.Today).SumAsync(i => (decimal?)i.Total) ?? 0;
        return new StatData(sum.ToShortMoney(), sum > 0 ? "text-danger" : null, "Xem hóa đơn quá hạn →", "/Invoices?overdue=true");
    }

    private async Task<StatData> SavingsAsync()
    {
        var withPr = Spent.Where(p => p.PurchaseRequestId != null);
        var estimates = await _db.PurchaseRequests.Where(r => withPr.Any(p => p.PurchaseRequestId == r.Id)).SumAsync(r => (decimal?)r.EstimatedTotal) ?? 0;
        var v = estimates - (await withPr.SumAsync(p => (decimal?)p.SubTotal) ?? 0);
        return new StatData(v.ToShortMoney(), v >= 0 ? "text-success" : "text-danger");
    }

    private async Task<List<(string Month, decimal Amount)>> TrendAsync(int months)
    {
        var first = MonthStart.AddMonths(-(months - 1));
        var byMonth = await Spent.Where(p => p.OrderDate >= first).GroupBy(p => new { p.OrderDate.Year, p.OrderDate.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Sum = g.Sum(p => p.SubTotal) }).ToListAsync();
        return Enumerable.Range(0, months).Select(i => first.AddMonths(i))
            .Select(m => ($"T{m.Month}/{m:yy}", byMonth.Where(x => x.Year == m.Year && x.Month == m.Month).Sum(x => x.Sum))).ToList();
    }

    private async Task<List<(string Name, decimal Amount)>> CategoryAsync(int rows) =>
        (await _db.PurchaseOrderLines.AsNoTracking()
            .Where(l => l.PurchaseOrder!.Status >= PoStatus.Approved && l.PurchaseOrder.Status != PoStatus.Cancelled && l.PurchaseOrder.OrderDate >= YearStart)
            .GroupBy(l => l.Item!.Category!.Name).Select(g => new { Name = g.Key, Sum = g.Sum(l => l.Amount) }).ToListAsync())
        .GroupBy(x => x.Name ?? "Khác").Select(g => (g.Key, g.Sum(x => x.Sum))).OrderByDescending(x => x.Item2).Take(rows).ToList();

    private async Task<List<(string Name, decimal Amount, decimal Rating)>> TopVendorsAsync(int rows)
    {
        var top = await Spent.Where(p => p.OrderDate >= YearStart && p.VendorId != null).GroupBy(p => p.VendorId!.Value)
            .Select(g => new { VendorId = g.Key, Sum = g.Sum(p => p.SubTotal) }).OrderByDescending(x => x.Sum).Take(rows).ToListAsync();
        var ids = top.Select(x => x.VendorId).ToList();
        var info = await _db.Vendors.AsNoTracking().Where(v => ids.Contains(v.Id)).Select(v => new { v.Id, v.Name, v.Rating }).ToDictionaryAsync(v => v.Id);
        return top.Where(x => info.ContainsKey(x.VendorId)).Select(x => (info[x.VendorId].Name, x.Sum, info[x.VendorId].Rating)).ToList();
    }

    private Task<List<PurchaseRequest>> MyRequestsAsync(int userId, int rows) =>
        _db.PurchaseRequests.AsNoTracking().Where(p => p.RequesterId == userId).OrderByDescending(p => p.CreatedAt).Take(rows).ToListAsync();

    private async Task<List<RoleTask>> TasksAsync(ClaimsPrincipal u)
    {
        var tasks = new List<RoleTask>(); var today = DateTime.Today; var me = u.GetUserId();
        void T(string label, int n, string url, bool alert = false) { if (n > 0) tasks.Add(new RoleTask(label, n, url, alert)); }
        if (u.IsPurchasing())
        {
            T("Đề nghị đã duyệt chờ mua hàng", await _db.PurchaseRequests.CountAsync(p => p.Status == PrStatus.Approved), "/PurchaseRequests?status=Approved");
            T("PO nháp chưa gửi", await _db.PurchaseOrders.CountAsync(p => p.Status == PoStatus.Draft), "/PurchaseOrders");
            T("PO quá hạn giao", await LatePoCountAsync(), "/PurchaseOrders?late=true", true);
            T("Phiếu kiểm tra chất lượng chờ thực hiện", await _db.QualityInspections.CountAsync(q => q.Status == InspectionStatus.Pending), "/QualityInspections?status=Pending");
            T("Khiếu nại NCC quá hạn phản hồi", await _db.VendorComplaints.CountAsync(c => c.Status == ComplaintStatus.Sent && c.ResponseDueDate < today), "/Complaints?status=Sent", true);
            T("Khiếu nại NCC đã phản hồi, chờ xử lý", await _db.VendorComplaints.CountAsync(c => c.Status == ComplaintStatus.Responded), "/Complaints?status=Responded");
            T("Biên bản nghiệm thu dịch vụ nháp", await _db.ServiceEntries.CountAsync(s => s.Status == ServiceEntryStatus.Draft), "/ServiceEntries?status=Draft");
            T("Phiếu trả hàng đang xử lý", await _db.VendorReturns.CountAsync(r => r.Status == ReturnStatus.Draft || r.Status == ReturnStatus.Sent), "/VendorReturns");
        }
        if (u.IsFinance())
        {
            T("Hóa đơn chờ đối chiếu", await _db.Invoices.CountAsync(i => i.Status == InvoiceStatus.Received), "/Invoices?status=Received");
            T("Hóa đơn lệch chờ xử lý", await _db.Invoices.CountAsync(i => i.Status == InvoiceStatus.Exception), "/Invoices?status=Exception", true);
            T("Đề nghị thanh toán đã duyệt, chờ chi", await _db.Payments.CountAsync(p => p.Status == PaymentStatus.Approved), "/Payments?status=Approved");
            T("Hóa đơn ghi có chờ xác nhận", await _db.VendorCreditNotes.CountAsync(c => c.Status == CreditNoteStatus.Received), "/CreditNotes");
        }
        if (u.IsAdmin() || u.IsInRole(AppRoles.Director))
        {
            T("Đề nghị chuyển ngân sách chờ duyệt", await _db.BudgetTransfers.CountAsync(t => t.Status == BudgetTransferStatus.Requested), "/Budgets/Transfers");
            T("Chứng từ chờ duyệt quá SLA", (await _sla.WaitingAsync((await _store.WorkflowAsync(_settings)).SlaHours)).Count(w => w.Over), "/Sla", true);
        }
        if (!u.IsAdmin() && !u.IsInRole(AppRoles.Director) && !u.IsInRole(AppRoles.Approver))
        {
            // người duyệt theo luồng cấu hình (vd. Kế toán): không có ô «Chứng từ chờ tôi duyệt» nên nhắc ở đây
            var flows = new ApprovalFlowService(_db);
            var waiting = 0;
            foreach (var t in ApprovalFlowRules.DocTypes) waiting += (await flows.PendingIdsAsync(u, t)).Count;
            T("Chứng từ chờ tôi duyệt", waiting, "/Approvals", true);
        }
        T("Đề nghị mua hàng của tôi bị từ chối", await _db.PurchaseRequests.CountAsync(p => p.RequesterId == me && p.Status == PrStatus.Rejected), "/PurchaseRequests?status=Rejected", true);
        return tasks;
    }
}
