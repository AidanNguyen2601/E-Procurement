using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Nhật ký email gửi nhà cung cấp: xem nội dung, gửi lại thư lỗi</summary>
[Authorize(Roles = AppRoles.Purchasing)]
public class VendorMailsController : ProcControllerBase
{
    public VendorMailsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(MailStatus? status, VendorMailKind? kind, string? keyword)
    {
        var q = Db.VendorEmails.AsNoTracking().Include(x => x.Vendor).AsQueryable();
        if (status.HasValue) q = q.Where(x => x.Status == status);
        if (kind.HasValue) q = q.Where(x => x.Kind == kind);
        if (!string.IsNullOrWhiteSpace(keyword)) { var k = keyword.Trim(); q = q.Where(x => x.Subject.Contains(k) || x.ToEmail.Contains(k) || x.Vendor!.Name.Contains(k)); }
        ViewBag.Status = status; ViewBag.Kind = kind; ViewBag.Keyword = keyword;
        ViewBag.Counts = await Db.VendorEmails.GroupBy(x => x.Status).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        return View(await q.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).PageAsync(this));
    }

    public async Task<IActionResult> Details(int id)
    {
        var m = await Db.VendorEmails.AsNoTracking().Include(x => x.Vendor).FirstOrDefaultAsync(x => x.Id == id);
        return m == null ? NotFound() : View(m);
    }

    /// <summary>Đưa thư lỗi / không gửi về hàng đợi (gửi ở chu kỳ kế tiếp)</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Resend(int id)
    {
        var m = await Db.VendorEmails.FirstOrDefaultAsync(x => x.Id == id);
        if (m == null) return NotFound();
        if (!VendorMailService.Requeue(m)) TempData["Error"] = I18n.T("Chỉ gửi lại được thư lỗi hoặc thư chưa gửi.");
        else
        {
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã đưa thư tới {0} vào hàng đợi gửi lại.", m.ToEmail);
        }
        return RedirectToAction(nameof(Details), new { id });
    }
}

/// <summary>Khung "Email gửi NCC" trên trang chứng từ (RFQ, đơn hàng, chỉ định)</summary>
public class VendorMailsViewComponent : ViewComponent
{
    private readonly EProcDbContext _db;
    public VendorMailsViewComponent(EProcDbContext db) => _db = db;

    public async Task<IViewComponentResult> InvokeAsync(DocType type, int id)
    {
        if (!UserClaimsPrincipal.IsPurchasing()) return Content("");
        var list = await _db.VendorEmails.AsNoTracking().Include(x => x.Vendor).Where(x => x.DocumentType == type && x.DocumentId == id)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(30).ToListAsync();
        return list.Count == 0 ? Content("") : View(list);
    }
}
