using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Kết quả xử lý một quyết định trên chứng từ có thể đi theo luồng duyệt cấu hình</summary>
/// <param name="Error">Khác null: không ghi quyết định, báo lỗi cho người dùng</param>
/// <param name="Pending">Đã duyệt bước của người dùng, chứng từ còn chờ bước kế tiếp (chưa đổi trạng thái chứng từ)</param>
/// <param name="Action">Nội dung nhật ký theo luồng (null = không theo luồng, nơi gọi ghi nội dung mặc định)</param>
public record FlowGate(string? Error, bool Pending, string? Action, string? Comment);

/// <summary>Luồng duyệt cấu hình cho các chứng từ ngoài đề nghị mua hàng và đơn hàng (thanh toán, tờ trình chỉ định, kế hoạch…)</summary>
public abstract partial class ProcControllerBase
{
    protected ApprovalFlowService FlowService => HttpContext?.RequestServices?.GetService<ApprovalFlowService>() ?? new ApprovalFlowService(Db);

    /// <summary>
    /// Chứng từ vừa trình: tìm luồng khớp (công ty, phòng ban, nhóm hàng, giá trị) và tạo các việc duyệt; vòng cũ (nếu có) bị dừng.
    /// null = không có luồng khớp hoặc luồng không có bước nào áp dụng: giữ quy tắc mặc định (Giám đốc duyệt). Chỉ thêm vào ngữ cảnh – nơi gọi lưu.
    /// </summary>
    protected async Task<string?> StartDocFlowAsync(DocType type, int id, int companyId, int ownerId, string? department, IEnumerable<int?> itemIds, decimal amount)
    {
        var flows = FlowService;
        await flows.CancelAsync(type, id);   // trình lại: dừng vòng cũ
        var start = await flows.StartAsync(type, id, companyId, ownerId, department, await flows.CategoriesAsync(itemIds), amount);
        if (start == null) return null;
        if (start.Completed)
        {
            // luồng khớp nhưng không bước nào còn phải duyệt (giá trị dưới ngưỡng mọi bước, hoặc người trình giữ mọi cấp): theo quy tắc mặc định
            await flows.CancelAsync(type, id);
            return null;
        }
        var action = $"Trình duyệt theo luồng {start.FlowName}";
        Log(type, id, action[..Math.Min(100, action.Length)]);
        foreach (var (a, note) in start.Logs) Log(type, id, a, note);
        return start.FlowName;
    }

    /// <summary>Người dùng quyết định được chứng từ đang chờ duyệt không: theo luồng thì người duyệt của bước hiện tại, không có luồng thì Giám đốc / Quản trị</summary>
    protected async Task<bool> MayDecideDocAsync(DocType type, int id) =>
        await FlowService.IsRunningAsync(type, id) ? await FlowService.CanDecideAsync(User, type, id) : User.IsAdmin() || User.IsInRole(AppRoles.Director);

    /// <summary>
    /// Ghi quyết định của người dùng vào luồng (nếu chứng từ đang đi theo luồng). Pending = còn bước sau: nơi gọi chỉ ghi nhật ký và lưu.
    /// Không có luồng: trả về ngay để nơi gọi xử lý như cũ.
    /// </summary>
    protected async Task<FlowGate> FlowDecideAsync(DocType type, int id, bool approve, string? comment)
    {
        if (!await FlowService.IsRunningAsync(type, id)) return new(null, false, null, comment);
        var d = await FlowService.DecideAsync(User, type, id, approve, comment);
        if (d.Error != null) return new(d.Error, false, null, comment);
        if (d.Outcome == FlowOutcome.Pending) Log(type, id, d.Action, d.Comment);
        return new(null, d.Outcome == FlowOutcome.Pending, d.Action, d.Comment);
    }

    /// <summary>Đề nghị thanh toán vừa lập (hoặc trở lại chờ duyệt): luồng theo phòng ban người lập, nhóm hàng của đơn / hợp đồng, số thực chi</summary>
    protected async Task<string?> StartPaymentFlowAsync(Payment p)
    {
        if (p.Status != PaymentStatus.Requested) return null;
        var dept = await Db.Users.Where(u => u.Id == p.RequestedById).Select(u => u.Department).FirstOrDefaultAsync();
        var items = new List<int?>();
        if (p.InvoiceId != null)
            items = await Db.Invoices.Where(i => i.Id == p.InvoiceId).SelectMany(i => Db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == i.PurchaseOrderId).Select(l => l.ItemId)).ToListAsync();
        else if (p.ContractId != null)
            items = await Db.ContractLines.Where(l => l.ContractId == p.ContractId).Select(l => l.ItemId).ToListAsync();
        return await StartDocFlowAsync(DocType.Payment, p.Id, p.CompanyId, p.RequestedById, dept, items, p.NetAmount);
    }
}
