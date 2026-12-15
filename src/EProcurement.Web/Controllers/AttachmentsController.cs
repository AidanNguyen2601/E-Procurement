using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>
/// File đính kèm chứng từ (lưu trong database): đề nghị mua hàng, tờ trình chỉ định thầu, gói thầu, hợp đồng.
/// Quyền theo từng loại chứng từ (<see cref="AttachmentRules"/>): đề nghị – người xem được đề nghị; loại khác – mua hàng và Giám đốc.
/// </summary>
[Authorize]
public class AttachmentsController : ProcControllerBase
{
    public AttachmentsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Download(int id)
    {
        var info = await Db.Attachments.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.DocumentType, x.DocumentId }).FirstOrDefaultAsync();
        if (info == null) return NotFound();
        if (!await AttachmentRules.CanReadAsync(Db, User, info.DocumentType, info.DocumentId)) return Forbid();
        var a = await Db.Attachments.AsNoTracking().FirstAsync(x => x.Id == id);
        return File(a.Data, a.ContentType, a.FileName);
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(64 * 1024 * 1024)]
    public async Task<IActionResult> Upload(DocType documentType, int documentId, IFormFile? file, string? note, string? returnUrl, bool isPublic = false)
    {
        var back = Back(returnUrl);
        if (!await MayManageAsync(documentType, documentId)) return Forbid();
        if (!await CanEditAsync(documentType, documentId)) { TempData["Error"] = I18n.T("Chứng từ không còn ở trạng thái cho phép đính kèm."); return back; }
        if (AttachmentRules.Problem(file, Settings.MaxAttachmentMb) is string problem) { TempData["Error"] = problem; return back; }

        var att = await AttachmentRules.BuildAsync(documentType, documentId, file!, note, Me);
        att.IsPublic = isPublic && documentType == DocType.Tender;
        var name = att.FileName;
        Db.Attachments.Add(att);
        Log(documentType, documentId, isPublic && documentType == DocType.Tender ? "Đăng tải file HSMT cho nhà thầu" : "Đính kèm file", name);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã đính kèm {0}.", name);
        return back;
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, string? returnUrl)
    {
        var a = await Db.Attachments.FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return NotFound();
        if (!await MayManageAsync(a.DocumentType, a.DocumentId)) return Forbid();
        if (!await CanEditAsync(a.DocumentType, a.DocumentId)) { TempData["Error"] = I18n.T("Chứng từ đã trình duyệt, không xóa file được."); return Back(returnUrl); }
        Db.Attachments.Remove(a);
        Log(a.DocumentType, a.DocumentId, "Xóa file đính kèm", a.FileName);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã xóa {0}.", a.FileName);
        return Back(returnUrl);
    }

    /// <summary>Gói thầu: chuyển file giữa "HSMT công khai cho nhà thầu" và "nội bộ" (chỉ trước đóng thầu)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePublic(int id, string? returnUrl)
    {
        var a = await Db.Attachments.FirstOrDefaultAsync(x => x.Id == id && x.DocumentType == DocType.Tender);
        if (a == null) return NotFound();
        if (!await CanEditAsync(a.DocumentType, a.DocumentId)) { TempData["Error"] = I18n.T("Gói thầu đã đóng thầu – không đổi được."); return Back(returnUrl); }
        a.IsPublic = !a.IsPublic;
        Log(a.DocumentType, a.DocumentId, a.IsPublic ? "Công khai file HSMT cho nhà thầu" : "Ngừng công khai file", a.FileName);
        await Db.SaveChangesAsync();
        return Back(returnUrl);
    }

    /// <summary>Ai được thêm / xóa tệp: đề nghị mua hàng – chính người đề nghị; loại khác – bộ phận mua hàng</summary>
    private async Task<bool> MayManageAsync(DocType type, int id) =>
        type == DocType.PR ? await Db.PurchaseRequests.AnyAsync(p => p.Id == id && p.RequesterId == Me) : User.IsPurchasing();

    /// <summary>Chỉ đính kèm / xóa khi chứng từ còn đang soạn</summary>
    private async Task<bool> CanEditAsync(DocType type, int id) => type switch
    {
        DocType.PR => await Db.PurchaseRequests.AnyAsync(p => p.Id == id && (p.Status == PrStatus.Draft || p.Status == PrStatus.Rejected)),
        DocType.DirectAward => await Db.DirectAwards.AnyAsync(d => d.Id == id && d.Status == DirectAwardStatus.Draft),
        // HSMT, phụ lục: khi lập và trong thời gian mời thầu (trước đóng thầu)
        DocType.Tender => await Db.Tenders.AnyAsync(t => t.Id == id && (t.Status == TenderStatus.Draft || (t.Status == TenderStatus.Published && t.ClosingAt > DateTime.Now))),
        DocType.Contract => await Db.Contracts.AnyAsync(c => c.Id == id && c.Status == ContractStatus.Active),
        _ => false
    };

    private IActionResult Back(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Home");
}
