using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class VendorsController : ProcControllerBase
{
    public VendorsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(string? keyword, VendorStatus? status, int? categoryId)
    {
        var q = Db.Vendors.Include(v => v.Categories).ThenInclude(c => c.Category).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
            q = q.Where(v => v.Name.Contains(keyword) || v.Code.Contains(keyword) || v.TaxCode.Contains(keyword));
        if (status.HasValue) q = q.Where(v => v.Status == status);
        if (categoryId.HasValue) q = q.Where(v => v.Categories.Any(c => c.CategoryId == categoryId));
        ViewBag.Keyword = keyword; ViewBag.Status = status; ViewBag.CategoryId = categoryId;
        ViewBag.Categories = await Db.Categories.OrderBy(c => c.Name).ToListAsync();
        q = await CustomFilterAsync(CustomFieldTarget.Vendor, q, v => v.Id);
        var list = await q.OrderBy(v => v.Code).PageAsync(this);
        await CustomValuesAsync(list.Select(v => v.Id));
        var ids = list.Select(v => v.Id).ToList();
        ViewBag.Spend = await Db.PurchaseOrders.Where(p => p.VendorId != null && ids.Contains(p.VendorId.Value) && p.Status >= PoStatus.Approved && p.Status != PoStatus.Cancelled)
            .GroupBy(p => p.VendorId!.Value).Select(g => new { g.Key, Sum = g.Sum(p => p.SubTotal) }).ToDictionaryAsync(x => x.Key, x => x.Sum);
        return View(list);
    }

    public async Task<IActionResult> Details(int id)
    {
        var v = await Db.Vendors.Include(x => x.Categories).ThenInclude(c => c.Category).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return NotFound();
        ViewBag.Orders = await Db.PurchaseOrders.Where(p => p.VendorId == id).OrderByDescending(p => p.OrderDate).ToListAsync();
        ViewBag.Evaluations = await Db.VendorEvaluations.Include(e => e.Evaluator).Include(e => e.PurchaseOrder)
            .Where(e => e.VendorId == id).OrderByDescending(e => e.CreatedAt).ToListAsync();
        ViewBag.Rfqs = await Db.RfqVendors.Include(r => r.Rfq).ThenInclude(r => r!.Awards).Where(r => r.VendorId == id).OrderByDescending(r => r.RfqId).ToListAsync();
        ViewBag.PortalUsers = await Db.VendorUsers.AsNoTracking().Where(u => u.VendorId == id).OrderBy(u => u.CreatedAt).ToListAsync();
        ViewBag.Documents = await Db.VendorDocuments.AsNoTracking().Include(d => d.VerifiedBy).Where(d => d.VendorId == id).OrderBy(d => d.Type).ThenByDescending(d => d.UploadedAt)
            .Select(d => new VendorDocument { Id = d.Id, Type = d.Type, Number = d.Number, IssueDate = d.IssueDate, ExpiryDate = d.ExpiryDate, FileName = d.FileName, Size = d.Size,
                Status = d.Status, Note = d.Note, UploadedAt = d.UploadedAt, VerifiedAt = d.VerifiedAt, VerifiedBy = d.VerifiedBy }).ToListAsync();
        return View(v);
    }

    // ------------------------------------------------------------------ Cổng NCC: tài khoản & hồ sơ
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PortalUser(int id, int userId, string op)
    {
        var u = await Db.VendorUsers.FirstOrDefaultAsync(x => x.Id == userId && x.VendorId == id);
        if (u == null) return NotFound();
        switch (op)
        {
            case "approve": u.IsApproved = true; u.IsActive = true; break;
            case "lock": u.IsActive = false; break;
            case "unlock": u.IsActive = true; u.FailedLogins = 0; u.LockoutEnd = null; break;
            case "resetpw":
                {
                    // Mật khẩu tạm đạt chính sách, chỉ hiện một lần cho người mua hàng chuyển cho NCC; NCC phải đổi ngay ở lần đăng nhập tới
                    var temp = PasswordPolicy.Generate();
                    u.PasswordHash = HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Identity.IPasswordHasher<VendorUser>>().HashPassword(u, temp);
                    u.PasswordChangedAt = DateTime.Now; u.MustChangePassword = true; u.FailedLogins = 0; u.LockoutEnd = null;
                    await Db.SaveChangesAsync();
                    TempData["TempPassword"] = u.Email + "|" + temp;
                    TempData["Success"] = I18n.T("Đã đặt lại mật khẩu cổng cho {0}. Mật khẩu tạm chỉ hiện một lần – chuyển cho NCC qua kênh an toàn; NCC phải đổi ngay khi đăng nhập.", u.Email);
                    return RedirectToAction(nameof(Details), new { id });
                }
            default: return BadRequest();
        }
        await Db.SaveChangesAsync();
        TempData["Success"] = op switch { "approve" => I18n.T("Đã xác nhận tài khoản {0}.", u.Email), "lock" => I18n.T("Đã khóa tài khoản {0}.", u.Email), _ => I18n.T("Đã mở khóa {0}.", u.Email) };
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director)]
    public async Task<IActionResult> Document(int id, int docId)
    {
        var d = await Db.VendorDocuments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == docId && x.VendorId == id);
        return d == null ? NotFound() : File(d.Data, d.ContentType, d.FileName);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyDocument(int id, int docId, bool accept, string? note)
    {
        var d = await Db.VendorDocuments.FirstOrDefaultAsync(x => x.Id == docId && x.VendorId == id);
        if (d == null) return NotFound();
        if (!accept && string.IsNullOrWhiteSpace(note)) { TempData["Error"] = I18n.T("Nhập lý do không chấp nhận hồ sơ."); return RedirectToAction(nameof(Details), new { id }); }
        d.Status = accept ? VendorDocumentStatus.Verified : VendorDocumentStatus.Rejected;
        d.Note = string.IsNullOrWhiteSpace(note) ? d.Note : note.Trim(); d.VerifiedById = Me; d.VerifiedAt = DateTime.Now;
        await Db.SaveChangesAsync();
        TempData["Success"] = accept ? I18n.T("Đã xác minh hồ sơ.") : I18n.T("Đã đánh dấu hồ sơ không chấp nhận.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Create()
    {
        var n = await Db.Vendors.CountAsync() + 1;
        var v = new Vendor { Code = $"NCC{n:000}", PaymentTerms = "Thanh toán 30 ngày sau khi nhận hàng và hóa đơn" };
        while (await Db.Vendors.AnyAsync(x => x.Code == v.Code)) v.Code = $"NCC{++n:000}";
        ViewBag.AllCategories = await Db.Categories.OrderBy(c => c.Name).ToListAsync();
        ViewBag.Selected = new List<int>();
        return View("Form", v);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Edit(int id)
    {
        var v = await Db.Vendors.Include(x => x.Categories).FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return NotFound();
        ViewBag.AllCategories = await Db.Categories.OrderBy(c => c.Name).ToListAsync();
        ViewBag.Selected = v.Categories.Select(c => c.CategoryId).ToList();
        ViewData["RowVersion"] = Concurrency.Token(v);
        return View("Form", v);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(Vendor model, List<int> categoryIds)
    {
        if (await Db.Vendors.AnyAsync(v => v.Code == model.Code && v.Id != model.Id))
            ModelState.AddModelError(nameof(model.Code), I18n.T("Mã NCC đã tồn tại"));
        if (await Db.Vendors.AnyAsync(v => v.TaxCode == model.TaxCode && v.Id != model.Id))
            ModelState.AddModelError(nameof(model.TaxCode), I18n.T("Mã số thuế đã được đăng ký cho NCC khác"));
        if (!string.IsNullOrWhiteSpace(model.TaxCode) && !TaxCode.FormatOk(model.TaxCode))
            ModelState.AddModelError(nameof(model.TaxCode), I18n.T("Mã số thuế gồm 10 số, hoặc 13 số cho đơn vị phụ thuộc (VD: 0101248141 hoặc 0101248141-001)."));
        if (categoryIds.Count == 0) ModelState.AddModelError(string.Empty, I18n.T("Chọn ít nhất một nhóm hàng NCC cung cấp."));
        var custom = await CustomFieldStore.ReadAsync(Db, CustomFieldTarget.Vendor, Request, ModelState);
        if (!ModelState.IsValid)
        {
            ViewBag.AllCategories = await Db.Categories.OrderBy(c => c.Name).ToListAsync();
            ViewBag.Selected = categoryIds;
            return View("Form", model);
        }

        Vendor v;
        if (model.Id == 0)
        {
            v = model; if (!User.IsFinance()) { v.TaxProfile = TaxProfile.Domestic; v.SupplyKind = null; v.EarlyDiscountPercent = 0; v.EarlyDiscountDays = 0; }
            v.CreatedAt = DateTime.Now;
            v.Rating = 0;
            v.Categories = new List<VendorCategory>();
            v.MailLanguage = v.MailLanguage == I18n.EnCode ? I18n.EnCode : null;
            Db.Vendors.Add(v);
            await Db.SaveChangesAsync();
        }
        else
        {
            v = await Db.Vendors.Include(x => x.Categories).FirstOrDefaultAsync(x => x.Id == model.Id) ?? throw new InvalidOperationException();
            v.Code = model.Code; v.Name = model.Name; v.TaxCode = model.TaxCode; v.Address = model.Address; v.Phone = model.Phone;
            v.Email = model.Email; v.MailLanguage = model.MailLanguage == I18n.EnCode ? I18n.EnCode : null; v.ContactPerson = model.ContactPerson; v.ContactPhone = model.ContactPhone; // Tài khoản ngân hàng chỉ đổi qua VendorBankChanges
            v.PaymentTerms = model.PaymentTerms; v.Status = model.Status; v.Note = model.Note;
            if (User.IsFinance()) { v.EarlyDiscountPercent = model.EarlyDiscountPercent; v.EarlyDiscountDays = model.EarlyDiscountPercent > 0 ? model.EarlyDiscountDays : 0; }
            if (User.IsFinance()) { v.TaxProfile = model.TaxProfile; v.SupplyKind = model.TaxProfile == TaxProfile.ForeignContractor ? model.SupplyKind ?? SupplyKind.Services : null; } // diện thuế ảnh hưởng số tiền chi: chỉ kế toán đổi
            v.BusinessSector = string.IsNullOrWhiteSpace(model.BusinessSector) ? null : model.BusinessSector.Trim();
        }

        // Đồng bộ nhóm hàng
        var current = await Db.VendorCategories.Where(c => c.VendorId == v.Id).ToListAsync();
        Db.VendorCategories.RemoveRange(current.Where(c => !categoryIds.Contains(c.CategoryId)));
        foreach (var cid in categoryIds.Where(cid => current.All(c => c.CategoryId != cid)))
            Db.VendorCategories.Add(new VendorCategory { VendorId = v.Id, CategoryId = cid });

        await Db.SaveChangesAsync();
        if (custom != null) await custom.SaveAsync(Db, v.Id, Me);
        TempData["Success"] = I18n.T("Đã lưu nhà cung cấp {0}.", v.Name);
        if (!TaxCode.ChecksumOk(v.TaxCode)) TempData["Error"] = I18n.T("Lưu ý: MST {0} không đúng quy tắc kiểm tra chữ số cuối – kiểm tra lại với giấy đăng ký doanh nghiệp / cơ quan thuế.", v.TaxCode);
        return RedirectToAction(nameof(Details), new { id = v.Id });
    }

    /// <summary>Thẩm định / tạm ngưng / đưa vào danh sách đen</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStatus(int id, VendorStatus status, string? note)
    {
        var v = await Db.Vendors.FindAsync(id);
        if (v == null) return NotFound();
        v.Status = status;
        if (!string.IsNullOrWhiteSpace(note)) v.Note = $"{DateTime.Today:dd/MM/yyyy}: {note}" + (string.IsNullOrEmpty(v.Note) ? "" : "\n" + v.Note);
        await Db.SaveChangesAsync();
        TempData["Success"] = $"{v.Name}: {status.GetDisplayName()}.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
