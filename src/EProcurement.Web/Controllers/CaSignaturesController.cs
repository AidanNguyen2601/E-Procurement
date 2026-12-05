using System.Security.Cryptography.X509Certificates;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public record CaPanelModel(DocType Type, int Id, List<(CaSignature Sig, CaStatus Status)> Items, bool CanUpload);

/// <summary>Chữ ký số CA (CMS / PKCS#7 tách rời): tải nội dung chuẩn hóa về, ký bằng chứng thư số ở ngoài hệ thống, tải tệp chữ ký lên để hệ thống xác minh và lưu</summary>
[Authorize]
public class CaSignaturesController : Controller
{
    private static readonly DocType[] Supported = { DocType.PR, DocType.PO, DocType.RFQ, DocType.DirectAward, DocType.Tender, DocType.Contract, DocType.Invoice, DocType.Payment, DocType.Plan, DocType.SelectionPlan, DocType.Prequalification, DocType.StandardPriceList, DocType.BankChange };
    private readonly EProcDbContext _db;
    private readonly SignatureService _sig;
    private readonly CaSignatureService _ca;
    public CaSignaturesController(EProcDbContext db, SignatureService sig, CaSignatureService ca) { _db = db; _sig = sig; _ca = ca; }

    public static bool IsSupported(DocType t) => Supported.Contains(t);

    private IActionResult Back(DocType type, int id, string? msg = null, bool error = false)
    {
        if (msg != null) TempData[error ? "Error" : "Success"] = msg;
        return Redirect(NotificationService.UrlOf(type, id));
    }

    /// <summary>Nội dung chuẩn hóa của chứng từ – đây là tệp cần ký (ví dụ: openssl cms -sign -binary -outform DER -nodetach… hoặc phần mềm ký của CA, xuất chữ ký tách rời .p7s)</summary>
    [Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant + "," + AppRoles.Approver)]
    public async Task<IActionResult> Content(DocType type, int id)
    {
        if (!IsSupported(type)) return NotFound();
        var bytes = await _sig.ContentBytesAsync(type, id);
        return bytes == null ? NotFound() : File(bytes, "application/json", $"noi-dung-can-ky-{type}-{id}.json");
    }

    [Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant + "," + AppRoles.Approver)]
    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(2_000_000)]
    public async Task<IActionResult> Upload(DocType type, int id, IFormFile? file, string? note)
    {
        if (!IsSupported(type)) return NotFound();
        byte[]? data = null;
        if (file is { Length: > 0 and <= 1_000_000 }) { using var ms = new MemoryStream(); await file.CopyToAsync(ms); data = ms.ToArray(); }
        if (CaRules.ValidateUpload(data ?? (file?.Length > 1_000_000 ? new byte[1_000_001] : null)) is string e) return Back(type, id, I18n.T(e), true);
        var (s, err) = await _ca.UploadAsync(type, id, data!, User.GetUserId(), note, DateTime.Now);
        if (s == null) return Back(type, id, I18n.T("Không nhận chữ ký: {0}", err ?? ""), true);
        return Back(type, id, s.Trusted ? I18n.T("Đã xác minh và lưu chữ ký số của {0}.", CaRules.CommonName(s.SignerSubject)) : I18n.T("Chữ ký đúng nhưng CA chưa nằm trong danh sách tin cậy – đã lưu ở trạng thái chưa tin cậy."));
    }

    // ---------------------------------------------------------------- CA tin cậy
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Trust()
    {
        ViewData["Title"] = "CA tin cậy (chữ ký số)";
        return View(await _db.TrustedCas.AsNoTracking().OrderBy(c => c.Subject).ToListAsync());
    }

    [Authorize(Roles = AppRoles.Admin)]
    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(2_000_000)]
    public async Task<IActionResult> AddTrust(IFormFile? file, string? note)
    {
        if (file == null || file.Length == 0 || file.Length > 100_000) { TempData["Error"] = I18n.T("Chọn tệp chứng thư số CA (.cer / .crt / .pem, tối đa 100 KB)."); return RedirectToAction(nameof(Trust)); }
        using var ms = new MemoryStream(); await file.CopyToAsync(ms);
        var cert = CaRules.ParseCertificate(ms.ToArray());
        if (cert == null) { TempData["Error"] = I18n.T("Không đọc được chứng thư số."); return RedirectToAction(nameof(Trust)); }
        if (cert.HasPrivateKey) { TempData["Error"] = I18n.T("Tệp chứa khóa riêng – chỉ nhập chứng thư công khai của CA."); return RedirectToAction(nameof(Trust)); }
        if (cert.NotAfter < DateTime.Now) { TempData["Error"] = I18n.T("Chứng thư CA đã hết hạn."); return RedirectToAction(nameof(Trust)); }
        if (await _db.TrustedCas.AnyAsync(c => c.Thumbprint == cert.Thumbprint)) { TempData["Error"] = I18n.T("CA này đã có trong danh sách."); return RedirectToAction(nameof(Trust)); }
        _db.TrustedCas.Add(new TrustedCa { Subject = cert.Subject.Length > 500 ? cert.Subject[..500] : cert.Subject, Thumbprint = cert.Thumbprint, CertificateData = cert.RawData, NotAfter = cert.NotAfter, Note = note?.Trim(), AddedById = User.GetUserId() });
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã thêm CA tin cậy.");
        return RedirectToAction(nameof(Trust));
    }

    [Authorize(Roles = AppRoles.Admin)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleTrust(int id)
    {
        var c = await _db.TrustedCas.FindAsync(id); if (c == null) return NotFound();
        c.IsActive = !c.IsActive; await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Trust));
    }

    // ---------------------------------------------------------------- tổng hợp
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Chữ ký số CA đã lưu";
        var list = await _db.CaSignatures.AsNoTracking().Include(s => s.UploadedBy).OrderByDescending(s => s.UploadedAt).Take(200).ToListAsync();
        return View(list);
    }
}

public class CaSignaturesViewComponent : ViewComponent
{
    private readonly CaSignatureService _ca;
    public CaSignaturesViewComponent(CaSignatureService ca) => _ca = ca;
    public async Task<IViewComponentResult> InvokeAsync(DocType type, int id)
    {
        var u = UserClaimsPrincipal;
        var can = u.IsPurchasing() || u.IsFinance() || u.IsInRole(AppRoles.Director) || u.IsInRole(AppRoles.Approver);
        return View(new CaPanelModel(type, id, await _ca.StatusAsync(type, id, DateTime.Now), can));
    }
}
