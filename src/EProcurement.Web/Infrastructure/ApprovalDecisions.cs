using System.Security.Claims;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc "ai được xem / duyệt gì" dùng chung cho web và ứng dụng điện thoại</summary>
public static class ApprovalRules
{
    /// <summary>Đề nghị đang chờ người này duyệt (chưa sắp xếp, chưa giới hạn số dòng)</summary>
    public static IQueryable<PurchaseRequest> PendingRequests(IQueryable<PurchaseRequest> q, ClaimsPrincipal user)
    {
        if (user.IsAdmin()) return q.Where(p => p.Status == PrStatus.Submitted || p.Status == PrStatus.PendingDirector);
        if (user.IsInRole(AppRoles.Director)) return q.Where(p => p.Status == PrStatus.PendingDirector);
        var dept = user.GetDepartment();
        var me = user.GetUserId();
        return q.Where(p => p.Status == PrStatus.Submitted && p.Department == dept && p.RequesterId != me);
    }

    public static bool CanDecide(PurchaseRequest pr, ClaimsPrincipal user)
    {
        if (pr.RequesterId == user.GetUserId() && !user.IsAdmin()) return false; // không tự duyệt
        return pr.Status switch
        {
            PrStatus.Submitted => user.IsAdmin() || (user.IsInRole(AppRoles.Approver) && pr.Department == user.GetDepartment()),
            PrStatus.PendingDirector => user.IsAdmin() || user.IsInRole(AppRoles.Director),
            _ => false
        };
    }

    /// <summary>Quyền xem PR: người đề nghị, trưởng bộ phận cùng phòng, Giám đốc, mua hàng, quản trị</summary>
    public static bool CanView(PurchaseRequest pr, ClaimsPrincipal user) =>
        pr.RequesterId == user.GetUserId() || user.IsInRole(AppRoles.Director) || user.IsPurchasing()
        || (user.IsInRole(AppRoles.Approver) && pr.Department == user.GetDepartment());

    /// <summary>Đơn mua hàng: bộ phận mua hàng, Giám đốc, kế toán được xem</summary>
    public static bool CanViewOrders(ClaimsPrincipal user) => user.IsPurchasing() || user.IsInRole(AppRoles.Director) || user.IsInRole(AppRoles.Accountant);

    public static bool CanDecideOrders(ClaimsPrincipal user) => user.IsAdmin() || user.IsInRole(AppRoles.Director);
}

/// <summary>Kết quả xét một quyết định: Error khác null = không được ghi nhận; ngược lại Action / Comment là dòng nhật ký cần lưu</summary>
public record Decision(string? Error, string Action = "", string? Comment = null)
{
    public bool Ok => Error == null;
}

/// <summary>
/// Duyệt / từ chối đề nghị mua hàng và đơn mua hàng. Chỉ đổi trạng thái trên đối tượng đã nạp; nơi gọi ghi nhật ký và lưu.
/// Nơi gọi phải kiểm quyền (<see cref="ApprovalRules"/>) trước.
/// </summary>
public class ApprovalDecisions
{
    private readonly EProcDbContext _db;
    private readonly ApprovalMatrix _matrix;
    private readonly BudgetService _budgets;
    private readonly SettingsStore _store;
    private readonly ProcurementSettings _settings;

    public ApprovalDecisions(EProcDbContext db, ApprovalMatrix matrix, BudgetService budgets, SettingsStore store, IOptions<ProcurementSettings> s)
    { _db = db; _matrix = matrix; _budgets = budgets; _store = store; _settings = s.Value; }

    public bool BudgetBlocks => string.Equals(_settings.BudgetControl, "Block", StringComparison.OrdinalIgnoreCase);

    /// <summary>Kiểm tra ngân sách theo chế độ cấu hình: trả về thông điệp vượt / thiếu ngân sách (null = ổn hoặc đã tắt kiểm soát)</summary>
    public async Task<string?> BudgetProblemAsync(PurchaseRequest pr, bool localize = true)
    {
        if (string.Equals(_settings.BudgetControl, "Off", StringComparison.OrdinalIgnoreCase)) return null;
        if (!_db.Entry(pr).Collection(p => p.Lines).IsLoaded) await _db.Entry(pr).Collection(p => p.Lines).LoadAsync();
        return BudgetService.Problem(await _budgets.CheckAsync(pr), localize);
    }

    public async Task<Decision> RequestAsync(PurchaseRequest pr, bool approve, string? comment)
    {
        if (!approve && string.IsNullOrWhiteSpace(comment)) return new(I18n.T("Vui lòng nhập lý do từ chối."));
        var level = pr.Status == PrStatus.Submitted ? "Trưởng bộ phận" : "Giám đốc";
        if (approve && await BudgetProblemAsync(pr) is string budget)
        {
            if (BudgetBlocks) return new(I18n.T("Không duyệt được – vượt / chưa có ngân sách: ") + budget);
            if (string.IsNullOrWhiteSpace(comment)) return new(I18n.T("Đề nghị vượt / chưa có ngân sách – nhập ý kiến (lý do chấp thuận) khi duyệt. ") + budget);
            comment = $"{comment.Trim()} [Duyệt vượt ngân sách: {await BudgetProblemAsync(pr, localize: false)}]";
        }
        if (!approve)
        {
            pr.Status = PrStatus.Rejected;
            return new(null, $"{level} từ chối", comment);
        }
        if (pr.Status == PrStatus.Submitted)
        {
            pr.Status = pr.EstimatedTotal > await _matrix.PrDirectorAsync(pr.Department) ? PrStatus.PendingDirector : PrStatus.Approved;
            return new(null, "Trưởng bộ phận duyệt", comment);
        }
        pr.Status = PrStatus.Approved;
        return new(null, "Giám đốc duyệt", comment);
    }

    public async Task<Decision> OrderAsync(PurchaseOrder po, ClaimsPrincipal user, bool approve, string? comment)
    {
        var me = user.GetUserId();
        if (await ConflictRules.BlockAsync(_db, me, po.VendorId) is string conflict) return new(conflict);
        if (approve && Sod.Guard(await Sod.SettingsAsync(_store), Sod.PoApprove, me, new int?[] { await Sod.PoCreatorAsync(_db, po.Id) }, I18n.T("người lập PO không được tự duyệt PO đó")) is string sod)
            return new(sod);
        if (!approve && string.IsNullOrWhiteSpace(comment)) return new(I18n.T("Vui lòng nhập lý do trả lại."));
        po.Status = approve ? PoStatus.Approved : PoStatus.Draft;
        return new(null, approve ? "Giám đốc duyệt" : "Giám đốc trả lại", comment);
    }
}

/// <summary>Dòng nhật ký phê duyệt: thêm ghi chú ủy quyền, cắt cho vừa cột</summary>
public static class ApprovalLog
{
    public static ApprovalHistory Entry(ClaimsPrincipal user, DocType type, int id, string action, string? comment = null)
    {
        if (user.DelegationNote(action) is string note) comment = string.IsNullOrWhiteSpace(comment) ? note : comment + " " + note;
        // Cột Action tối đa 100 ký tự, Comment 1000: phần thừa của Action chuyển sang Comment thay vì làm lỗi lưu
        if (action.Length > 100)
        {
            comment = string.IsNullOrWhiteSpace(comment) ? "…" + action[99..] : "…" + action[99..] + " | " + comment;
            action = action[..99] + "…";
        }
        if (comment?.Length > 1000) comment = comment[..999] + "…";
        return new ApprovalHistory { DocumentType = type, DocumentId = id, UserId = user.GetUserId(), Action = action, Comment = comment, CreatedAt = DateTime.Now };
    }
}
