using System.Security.Claims;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc tệp đính kèm dùng chung cho web và ứng dụng điện thoại: định dạng, dung lượng, ai được xem / thêm / xóa</summary>
public static class AttachmentRules
{
    public const int MaxFilesPerRequest = 10;
    public static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".pdf", ".jpg", ".jpeg", ".png", ".doc", ".docx", ".xls", ".xlsx", ".msg", ".eml", ".txt", ".zip" };
    public static string Accept => string.Join(",", Extensions);

    public static string? Problem(IFormFile? file, int maxMb)
    {
        if (file == null || file.Length == 0) return I18n.T("Chọn file cần đính kèm.");
        if (file.Length > maxMb * 1024L * 1024L) return I18n.T("File vượt quá {0} MB.", maxMb);
        var ext = Path.GetExtension(file.FileName);
        return Extensions.Contains(ext) ? null : I18n.T("Không hỗ trợ định dạng {0}. Cho phép: {1}.", ext, string.Join(", ", Extensions));
    }

    public static async Task<Attachment> BuildAsync(DocType type, int id, IFormFile file, string? note, int userId)
    {
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var name = Path.GetFileName(file.FileName);
        return new Attachment
        {
            DocumentType = type, DocumentId = id, FileName = name.Length > 260 ? name[^260..] : name,
            ContentType = string.IsNullOrEmpty(file.ContentType) || file.ContentType.Length > 100 ? "application/octet-stream" : file.ContentType,
            Size = file.Length, Data = ms.ToArray(), Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim() is { Length: > 300 } n ? n[..300] : note.Trim(),
            UploadedById = userId, UploadedAt = DateTime.Now
        };
    }

    /// <summary>Đề nghị mua hàng: ai xem được đề nghị thì xem được tệp. Loại khác: mua hàng, Giám đốc, quản trị, người duyệt chứng từ theo luồng cấu hình.</summary>
    public static async Task<bool> CanReadAsync(EProcDbContext db, ClaimsPrincipal user, DocType type, int id)
    {
        if (type != DocType.PR) return user.IsPurchasing() || user.IsInRole(AppRoles.Director) || await ApprovalFlowService.IsApproverOfAsync(db, user, type, id);
        var pr = await db.PurchaseRequests.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        return pr != null && (ApprovalRules.CanView(pr, user) || await ApprovalFlowService.IsApproverOfAsync(db, user, DocType.PR, id));
    }

    public static bool CanEditPr(PurchaseRequest pr, int userId) => pr.RequesterId == userId && pr.Status is (PrStatus.Draft or PrStatus.Rejected);
}
