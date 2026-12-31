using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Luồng duyệt cấu hình cho đề nghị thanh toán (ngoài đề nghị mua hàng và đơn hàng)</summary>
public abstract partial class ProcControllerBase
{
    /// <summary>
    /// Đề nghị thanh toán vừa lập (hoặc trở lại chờ duyệt): tìm luồng khớp (phòng ban người lập, nhóm hàng của đơn / hợp đồng, số thực chi) và tạo các việc duyệt.
    /// Không có luồng khớp (hoặc luồng không có bước áp dụng) thì giữ quy tắc mặc định: Giám đốc duyệt. Chỉ thêm vào ngữ cảnh – nơi gọi lưu.
    /// </summary>
    protected async Task<string?> StartPaymentFlowAsync(Payment p)
    {
        if (p.Status != PaymentStatus.Requested) return null;
        var flows = HttpContext?.RequestServices?.GetService<ApprovalFlowService>() ?? new ApprovalFlowService(Db);
        await flows.CancelAsync(DocType.Payment, p.Id);   // trình lại: dừng vòng cũ
        var dept = await Db.Users.Where(u => u.Id == p.RequestedById).Select(u => u.Department).FirstOrDefaultAsync();
        var items = new List<int?>();
        if (p.InvoiceId != null)
            items = await Db.Invoices.Where(i => i.Id == p.InvoiceId).SelectMany(i => Db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == i.PurchaseOrderId).Select(l => l.ItemId)).ToListAsync();
        else if (p.ContractId != null)
            items = await Db.ContractLines.Where(l => l.ContractId == p.ContractId).Select(l => l.ItemId).ToListAsync();
        var start = await flows.StartAsync(DocType.Payment, p.Id, p.CompanyId, p.RequestedById, dept, await flows.CategoriesAsync(items), p.NetAmount);
        if (start == null) return null;
        if (start.Completed)
        {
            // luồng khớp nhưng không bước nào áp dụng với số tiền này: theo quy tắc mặc định
            await flows.CancelAsync(DocType.Payment, p.Id);
            return null;
        }
        var action = $"Trình duyệt theo luồng {start.FlowName}";
        Log(DocType.Payment, p.Id, action[..Math.Min(100, action.Length)]);
        foreach (var (a, note) in start.Logs) Log(DocType.Payment, p.Id, a, note);
        return start.FlowName;
    }
}
