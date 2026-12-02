using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Thư viện văn bản, quy chuẩn, quy định pháp lý về đấu thầu: mọi người dùng nội bộ tra cứu; bộ phận mua hàng cập nhật và đối chiếu nguồn</summary>
[Authorize]
public class LegalLibraryController : Controller
{
    private const long MaxFile = 20 * 1024 * 1024;
    private static readonly HashSet<string> Ext = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".txt", ".zip" };
    private readonly EProcDbContext _db;
    public LegalLibraryController(EProcDbContext db) => _db = db;

    public async Task<IActionResult> Index(string? q, LegalDocType? type, LegalStatus? status, string? topic, bool all = false)
    {
        var qry = _db.LegalDocuments.AsNoTracking().Include(d => d.Files).AsQueryable();
        if (!all) qry = qry.Where(d => d.IsActive);
        if (type.HasValue) qry = qry.Where(d => d.Type == type);
        if (status.HasValue) qry = qry.Where(d => d.Status == status);
        if (!string.IsNullOrWhiteSpace(topic)) qry = qry.Where(d => d.Topic == topic);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var k = q.Trim();
            qry = qry.Where(d => d.Number.Contains(k) || d.Title.Contains(k) || (d.Summary != null && d.Summary.Contains(k)) || d.Provisions.Any(p => p.Content.Contains(k) || p.Label.Contains(k) || (p.Title != null && p.Title.Contains(k))));
        }
        ViewBag.Topics = await _db.LegalDocuments.AsNoTracking().Where(d => d.Topic != null).Select(d => d.Topic!).Distinct().OrderBy(t => t).ToListAsync();
        ViewBag.Q = q; ViewBag.Type = type; ViewBag.Status = status; ViewBag.Topic = topic; ViewBag.All = all;
        ViewBag.Total = await _db.LegalDocuments.CountAsync(d => d.IsActive); ViewBag.Unverified = await _db.LegalDocuments.CountAsync(d => d.IsActive && d.VerifiedAt == null);
        ViewData["Title"] = "Thư viện văn bản pháp lý";
        return View(await qry.OrderBy(d => d.Status).ThenByDescending(d => d.IssueDate).ThenBy(d => d.Number).Take(300).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var d = await _db.LegalDocuments.AsNoTracking().Include(x => x.Provisions).Include(x => x.Files).Include(x => x.VerifiedBy).FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        ViewBag.Relations = await _db.LegalRelations.AsNoTracking().Include(r => r.From).Include(r => r.To).Where(r => r.FromId == id || r.ToId == id).ToListAsync();
        ViewBag.Others = await _db.LegalDocuments.AsNoTracking().Where(x => x.Id != id && x.IsActive).OrderBy(x => x.Number).Select(x => new { x.Id, x.Number, x.Title }).ToListAsync();
        ViewData["Title"] = d.Number; return View(d);
    }

    public async Task<IActionResult> File(int id, int fileId)
    {
        var f = await _db.LegalFiles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fileId && x.DocumentId == id);
        return f == null ? NotFound() : File(f.Data, f.ContentType, f.FileName);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public IActionResult Create() { ViewData["Title"] = "Thêm văn bản pháp lý"; return View("Form", new LegalDocument()); }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Edit(int id)
    {
        var d = await _db.LegalDocuments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id); if (d == null) return NotFound();
        ViewData["RowVersion"] = Concurrency.Token(d); ViewData["Title"] = "Sửa văn bản pháp lý"; return View("Form", d);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(LegalDocument model)
    {
        if (model.EffectiveDate.HasValue && model.ExpiryDate.HasValue && model.ExpiryDate < model.EffectiveDate) ModelState.AddModelError(nameof(model.ExpiryDate), I18n.T("Ngày hết hiệu lực phải sau ngày có hiệu lực."));
        if (!string.IsNullOrWhiteSpace(model.SourceUrl) && !(Uri.TryCreate(model.SourceUrl.Trim(), UriKind.Absolute, out var u) && u.Scheme is "https" or "http")) ModelState.AddModelError(nameof(model.SourceUrl), I18n.T("Liên kết nguồn phải bắt đầu bằng http:// hoặc https://."));
        if (await _db.LegalDocuments.AnyAsync(x => x.Number == model.Number.Trim() && x.Type == model.Type && x.Id != model.Id)) ModelState.AddModelError(nameof(model.Number), I18n.T("Văn bản cùng loại và số hiệu đã có trong thư viện."));
        if (!ModelState.IsValid) { ViewData["Title"] = "Thêm văn bản pháp lý"; return View("Form", model); }
        LegalDocument d;
        if (model.Id == 0) { d = new LegalDocument { CreatedById = User.GetUserId() }; _db.LegalDocuments.Add(d); }
        else d = await _db.LegalDocuments.FirstOrDefaultAsync(x => x.Id == model.Id) ?? throw new InvalidOperationException();
        d.Number = model.Number.Trim(); d.Title = model.Title.Trim(); d.Type = model.Type; d.Issuer = Clean(model.Issuer); d.IssueDate = model.IssueDate; d.EffectiveDate = model.EffectiveDate; d.ExpiryDate = model.ExpiryDate;
        d.Status = model.Status; d.Topic = Clean(model.Topic); d.Summary = Clean(model.Summary); d.SourceUrl = Clean(model.SourceUrl); d.Note = Clean(model.Note); d.IsActive = model.IsActive; d.UpdatedAt = DateTime.Now;
        if (model.Id != 0) { d.VerifiedAt = null; d.VerifiedById = null; }     // nội dung đổi → phải đối chiếu lại nguồn
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu văn bản {0}.", d.Number); return RedirectToAction(nameof(Details), new { id = d.Id });
    }
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Verify(int id)
    {
        var d = await _db.LegalDocuments.FirstOrDefaultAsync(x => x.Id == id); if (d == null) return NotFound();
        d.VerifiedAt = DateTime.Now; d.VerifiedById = User.GetUserId(); await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã ghi nhận đối chiếu với văn bản gốc."); return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddProvision(int id, string? label, string? title, string? content)
    {
        if (!await _db.LegalDocuments.AnyAsync(x => x.Id == id)) return NotFound();
        if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(content)) { TempData["Error"] = I18n.T("Nhập điều / khoản và nội dung."); return RedirectToAction(nameof(Details), new { id }); }
        _db.LegalProvisions.Add(new LegalProvision { DocumentId = id, Label = Trim(label, 80), Title = Clean(title) is { } t ? Trim(t, 300) : null, Content = Trim(content, 8000), SortOrder = await _db.LegalProvisions.CountAsync(p => p.DocumentId == id) + 1 });
        var d = await _db.LegalDocuments.FirstAsync(x => x.Id == id); d.VerifiedAt = null; d.VerifiedById = null; d.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync(); return RedirectToAction(nameof(Details), new { id });
    }
    private static string Trim(string s, int n) { s = s.Trim(); return s.Length > n ? s[..n] : s; }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveProvision(int id, int provisionId)
    {
        var p = await _db.LegalProvisions.FirstOrDefaultAsync(x => x.Id == provisionId && x.DocumentId == id);
        if (p != null) { _db.LegalProvisions.Remove(p); await _db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(MaxFile + 4096)]
    public async Task<IActionResult> Upload(int id, IFormFile? file)
    {
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Details), new { id }); }
        if (!await _db.LegalDocuments.AnyAsync(x => x.Id == id)) return NotFound();
        if (file == null || file.Length == 0) return Back(I18n.T("Chọn file cần tải lên."));
        if (file.Length > MaxFile) return Back(I18n.T("File vượt quá 20 MB."));
        if (!Ext.Contains(Path.GetExtension(file.FileName))) return Back(I18n.T("Không hỗ trợ định dạng {0}. Cho phép: {1}.", Path.GetExtension(file.FileName), string.Join(", ", Ext)));
        using var ms = new MemoryStream(); await file.CopyToAsync(ms);
        _db.LegalFiles.Add(new LegalFile { DocumentId = id, FileName = Path.GetFileName(file.FileName), ContentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType, Size = file.Length, Data = ms.ToArray(), UploadedById = User.GetUserId() });
        await _db.SaveChangesAsync(); return Back();
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveFile(int id, int fileId)
    {
        var f = await _db.LegalFiles.FirstOrDefaultAsync(x => x.Id == fileId && x.DocumentId == id);
        if (f != null) { _db.LegalFiles.Remove(f); await _db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddRelation(int id, int otherId, LegalRelationKind kind)
    {
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Details), new { id }); }
        if (otherId == id) return Back(I18n.T("Không thể liên kết văn bản với chính nó."));
        if (!await _db.LegalDocuments.AnyAsync(x => x.Id == otherId)) return Back(I18n.T("Chọn văn bản liên quan."));
        if (await _db.LegalRelations.AnyAsync(r => r.FromId == id && r.ToId == otherId && r.Kind == kind)) return Back(I18n.T("Quan hệ này đã có."));
        _db.LegalRelations.Add(new LegalRelation { FromId = id, ToId = otherId, Kind = kind }); await _db.SaveChangesAsync(); return Back();
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveRelation(int id, int relationId)
    {
        var r = await _db.LegalRelations.FirstOrDefaultAsync(x => x.Id == relationId && (x.FromId == id || x.ToId == id));
        if (r != null) { _db.LegalRelations.Remove(r); await _db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Details), new { id });
    }
}
