using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Cấu hình tỷ lệ khấu trừ thuế nhà thầu nước ngoài / TNCN và tài khoản hạch toán để xuất ERP</summary>
[Authorize(Roles = AppRoles.Finance)]
public class WithholdingRulesController : Controller
{
    private readonly EProcDbContext _db; private readonly WithholdingService _svc;
    public WithholdingRulesController(EProcDbContext db, WithholdingService svc) { _db = db; _svc = svc; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Khấu trừ thuế khi thanh toán";
        var rules = await _svc.RulesAsync();
        ViewBag.Vendors = await _db.Vendors.AsNoTracking().Where(v => v.TaxProfile != TaxProfile.Domestic).OrderBy(v => v.Name).ToListAsync();
        return View(rules.OrderBy(r => r.Profile).ThenBy(r => r.Supply).ToList());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int id, decimal vatRate, decimal incomeTaxRate, decimal threshold, string? vatAccount, string? incomeTaxAccount, bool isActive)
    {
        var r = await _db.WithholdingRules.FindAsync(id);
        if (r == null) return NotFound();
        if (vatRate is < 0 or > 100 || incomeTaxRate is < 0 or > 100 || threshold < 0) { TempData["Error"] = I18n.T("Tỷ lệ phải từ 0 đến 100 và ngưỡng không âm."); return RedirectToAction(nameof(Index)); }
        r.VatRate = vatRate; r.IncomeTaxRate = incomeTaxRate; r.Threshold = threshold; r.IsActive = isActive;
        r.VatAccount = string.IsNullOrWhiteSpace(vatAccount) ? null : vatAccount.Trim(); r.IncomeTaxAccount = string.IsNullOrWhiteSpace(incomeTaxAccount) ? null : incomeTaxAccount.Trim();
        r.Note = (r.Note ?? "").Replace("Tham khảo", "Đã xác nhận bởi kế toán");
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu tỷ lệ khấu trừ. Chỉ áp dụng cho các đề nghị thanh toán duyệt từ bây giờ.");
        return RedirectToAction(nameof(Index));
    }
}
