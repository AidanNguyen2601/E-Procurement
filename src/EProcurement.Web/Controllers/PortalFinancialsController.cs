using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Cổng NCC – kê khai chỉ tiêu tài chính hằng năm (bộ phận mua hàng xác minh theo báo cáo tài chính đính kèm hồ sơ)</summary>
public class PortalFinancialsController : PortalControllerBase
{
    public PortalFinancialsController(EProcDbContext db) : base(db) { }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Chỉ tiêu tài chính";
        return View(await Db.VendorFinancials.AsNoTracking().Where(f => f.VendorId == MyVendor.Id).OrderByDescending(f => f.Year).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int year, decimal revenue, decimal profitAfterTax, decimal totalAssets, decimal equity, decimal totalDebt)
    {
        if (year < 2000 || year > DateTime.Today.Year) { TempData["Error"] = I18n.T("Năm tài chính không hợp lệ."); return RedirectToAction(nameof(Index)); }
        if (revenue < 0 || totalAssets < 0 || totalDebt < 0) { TempData["Error"] = I18n.T("Doanh thu, tổng tài sản và nợ phải trả không được âm."); return RedirectToAction(nameof(Index)); }
        if (totalAssets > 0 && Math.Abs(equity + totalDebt - totalAssets) > totalAssets * 0.05m) { TempData["Error"] = I18n.T("Vốn chủ sở hữu + nợ phải trả phải xấp xỉ tổng tài sản (sai lệch ≤ 5%)."); return RedirectToAction(nameof(Index)); }
        var f = await Db.VendorFinancials.FirstOrDefaultAsync(x => x.VendorId == MyVendor.Id && x.Year == year);
        if (f != null && f.Status == VendorFinancialStatus.Verified) { TempData["Error"] = I18n.T("Năm {0} đã được xác minh, không sửa được. Liên hệ bộ phận mua hàng.", year); return RedirectToAction(nameof(Index)); }
        if (f == null) { f = new VendorFinancial { VendorId = MyVendor.Id, Year = year }; Db.VendorFinancials.Add(f); }
        f.Revenue = Math.Round(revenue); f.ProfitAfterTax = Math.Round(profitAfterTax); f.TotalAssets = Math.Round(totalAssets); f.Equity = Math.Round(equity); f.TotalDebt = Math.Round(totalDebt);
        f.Status = VendorFinancialStatus.Declared; f.DeclaredByUserId = Me.Id; f.DeclaredAt = DateTime.Now; f.VerifiedById = null; f.VerifiedAt = null; f.Note = null;
        var buyers = await Db.Users.Where(u => u.IsActive && u.Role == AppRoles.Buyer).Select(u => u.Id).ToListAsync();
        await NotifyBuyersAsync(buyers, $"{MyVendor.Name} kê khai tài chính năm {year}", "Chờ xác minh", $"/VendorRisk/Details/{MyVendor.Id}");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã gửi kê khai năm {0}. Vui lòng tải báo cáo tài chính lên mục hồ sơ để được xác minh.", year);
        return RedirectToAction(nameof(Index));
    }
}
