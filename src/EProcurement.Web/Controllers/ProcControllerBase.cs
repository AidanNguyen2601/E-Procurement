using System.Text.Json;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Hàm dùng chung: nhật ký phê duyệt, danh mục hàng cho form dòng chứng từ, ngưỡng duyệt.</summary>
public abstract partial class ProcControllerBase : Controller
{
    protected readonly EProcDbContext Db;
    protected readonly ProcurementSettings Settings;

    protected ProcControllerBase(EProcDbContext db, IOptions<ProcurementSettings> settings)
    {
        Db = db;
        Settings = settings.Value;
    }

    protected int Me => User.GetUserId();

    /// <summary>Khoản chi bị tạm giữ vì NCC vừa đổi tài khoản ngân hàng (null = được chi)</summary>
    protected string? BankHoldBlock(Vendor? v) =>
        BankChangeRules.HoldUntil(v?.BankChangedAt, Settings.BankChangeHoldDays) is DateTime hold && hold > DateTime.Now
            ? I18n.T("Tài khoản NCC {0} vừa đổi – tạm giữ chi đến {1:dd/MM/yyyy HH:mm}.", v!.Name, hold) : null;

    /// <summary>Kiểm tra phân tách nhiệm vụ (chế độ Chặn): thông báo lỗi nếu người dùng nằm trong nhóm xung khắc, null nếu được phép</summary>
    protected async Task<string?> SodGuardAsync(string rule, IEnumerable<int?> conflicting, string what) =>
        Sod.Guard(await Sod.SettingsAsync(HttpContext.RequestServices.GetRequiredService<SettingsStore>()), rule, Me, conflicting, what);

    /// <summary>Chặn xử lý chứng từ của NCC mà người dùng đã khai báo quan hệ lợi ích (null = được xử lý)</summary>
    protected Task<string?> ConflictBlockAsync(params int?[] vendorIds) => ConflictRules.BlockAsync(Db, Me, vendorIds);

    private VendorMailService? _vendorMail;
    /// <summary>Email gửi nhà cung cấp (xếp hàng đợi, không làm hỏng nghiệp vụ khi lỗi)</summary>
    protected VendorMailService VendorMail => _vendorMail ??= HttpContext.RequestServices.GetRequiredService<VendorMailService>();

    private ApprovalMatrix? _matrix;
    protected ApprovalMatrix Matrix => _matrix ??= HttpContext.RequestServices.GetRequiredService<ApprovalMatrix>();

    protected void Log(DocType type, int id, string action, string? comment = null)
    {
        var h = ApprovalLog.Entry(User, type, id, action, comment);
        Db.ApprovalHistories.Add(h);
        _logged.Add(h);
    }

    private readonly List<ApprovalHistory> _logged = new();

    /// <summary>Action đã lưu ít nhất một bước nghiệp vụ (dùng để chỉ ký khi quyết định thực sự được ghi nhận)</summary>
    public bool HasSavedLog => _logged.Any(h => h.Id > 0);

    /// <summary>Sau mỗi action: các dòng nhật ký đã lưu thành công → sinh thông báo cho người liên quan</summary>
    public override async Task OnActionExecutionAsync(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context, Microsoft.AspNetCore.Mvc.Filters.ActionExecutionDelegate next)
    {
        var executed = await next();
        if (executed.Exception != null && !executed.ExceptionHandled) return;
        await PublishEventsAsync();
    }

    /// <summary>Sinh thông báo từ các dòng nhật ký đã lưu. Tách riêng để API điện thoại gọi sau khi dùng lại action của web</summary>
    [NonAction]
    public async Task PublishEventsAsync()
    {
        var saved = _logged.Where(h => h.Id > 0 && Db.Entry(h).State == EntityState.Unchanged)
            .Select(h => new DocEvent(h.DocumentType, h.DocumentId, h.UserId, h.Action, h.Comment)).ToList();
        if (saved.Count == 0) return;
        try { await HttpContext.RequestServices.GetRequiredService<NotificationService>().OnEventsAsync(saved); }
        catch (Exception ex)
        {
            // Thông báo lỗi không được làm hỏng nghiệp vụ đã lưu
            HttpContext.RequestServices.GetRequiredService<ILogger<ProcControllerBase>>().LogWarning(ex, "Không tạo được thông báo");
        }
        HttpContext.RequestServices.GetService<PushKick>()?.Request();   // đẩy ngay, không chờ vòng quét 30 phút
    }

    /// <summary>
    /// Gói mua sắm dùng để lập hồ sơ theo hình thức <paramref name="method"/>. Nhận packageId, hoặc prId (lấy gói của PR).
    /// Trả về gói + lỗi (PR chưa thuộc gói, gói chưa được duyệt trong KHLCNT, sai hình thức, đã có hồ sơ đang xử lý).
    /// </summary>
    protected async Task<(ProcurementPackage? Package, string? Error)> PackageForAsync(int? packageId, int? prId, ProcurementMethod method)
    {
        if (packageId == null && prId.HasValue)
        {
            packageId = await Db.PurchaseRequests.Where(p => p.Id == prId).Select(p => p.PackageId).FirstOrDefaultAsync();
            if (packageId == null) return (null, "Đề nghị chưa thuộc gói mua sắm. Lập gói mua sắm và trình KHLCNT trước khi lập hồ sơ lựa chọn NCC.");
        }
        if (packageId == null) return (null, null);
        var p = await Packages.LoadAsync(Db, packageId.Value);
        if (p == null) return (null, "Không tìm thấy gói mua sắm.");
        if (Packages.ExecuteProblem(p, method) is string err) return (p, err);
        if (await Packages.HasActiveDocumentAsync(Db, p.Id)) return (p, $"Gói {p.Number} đã có hồ sơ lựa chọn NCC / đơn hàng đang xử lý.");
        ViewBag.Package = p;
        return (p, null);
    }

    protected IActionResult BackToPackage(ProcurementPackage? p, int? prId, string msg)
    {
        TempData["Error"] = msg;
        return p != null ? RedirectToAction("Details", "Packages", new { id = p.Id })
            : prId.HasValue ? RedirectToAction("Details", "PurchaseRequests", new { id = prId }) : RedirectToAction("Index", "Packages");
    }

    protected Task<List<ApprovalHistory>> HistoryAsync(DocType type, int id) =>
        Db.ApprovalHistories.Include(h => h.User).Where(h => h.DocumentType == type && h.DocumentId == id)
            .OrderBy(h => h.CreatedAt).ToListAsync();

    /// <summary>Danh sách file đính kèm (không nạp nội dung) cho partial _Attachments</summary>
    protected async Task<AttachmentPanel> AttachmentPanelAsync(DocType type, int id, bool canEdit) =>
        new(type, id, canEdit,
            await Db.Attachments.AsNoTracking().Where(a => a.DocumentType == type && a.DocumentId == id).OrderBy(a => a.UploadedAt)
                .Select(a => new AttachmentInfo(a.Id, a.FileName, a.Size, a.Note, a.UploadedBy!.FullName, a.UploadedAt, a.IsPublic)).ToListAsync(),
            Request.Path + Request.QueryString);

    /// <summary>Danh mục hàng hóa (JSON) cho bộ soạn dòng chứng từ</summary>
    protected async Task LoadItemsJsonAsync()
    {
        ViewBag.ItemsJson = JsonSerializer.Serialize(await Db.Items.Include(i => i.Category).Where(i => i.IsActive).OrderBy(i => i.Code)
            .Select(i => new { id = i.Id, code = i.Code, name = i.Name, unit = i.Unit, price = i.ReferencePrice }).ToListAsync());
        // form đề nghị: hiện ô lý do khi thiết lập bắt buộc lý do cho cảnh báo trước khi mua
        if (HttpContext?.RequestServices.GetService<SettingsStore>() is { } store) ViewBag.CheckPolicy = (await store.PurchaseChecksAsync()).PrPolicy;
    }

    /// <summary>Bỏ dòng trống, kiểm tra số lượng</summary>
    protected List<LineInput> CleanLines(List<LineInput> lines, string prefix = "Lines")
    {
        var result = lines.Where(l => l.ItemId.HasValue || !string.IsNullOrWhiteSpace(l.Description)).ToList();
        if (result.Count == 0) ModelState.AddModelError(string.Empty, I18n.T("Chứng từ cần ít nhất một dòng hàng hóa / dịch vụ."));
        foreach (var l in result)
        {
            if (string.IsNullOrWhiteSpace(l.Description)) ModelState.AddModelError(string.Empty, I18n.T("Mỗi dòng cần có diễn giải."));
            if (l.Quantity <= 0) ModelState.AddModelError(string.Empty, I18n.T("Số lượng dòng \"{0}\" phải lớn hơn 0.", l.Description));
        }
        return result;
    }

    /// <summary>Quyền xem PR: người đề nghị, trưởng bộ phận cùng phòng, Giám đốc, mua hàng, quản trị</summary>
    protected bool CanViewPr(PurchaseRequest pr) => ApprovalRules.CanView(pr, User);
}
