using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Tỷ giá theo ngày và vị thế ngoại tệ của các hợp đồng đang thực hiện</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class ExchangeRatesController : Controller
{
    private readonly EProcDbContext _db;
    public ExchangeRatesController(EProcDbContext db) => _db = db;

    public async Task<IActionResult> Index(string? currency)
    {
        var all = await _db.ExchangeRates.AsNoTracking().OrderByDescending(r => r.Date).ThenBy(r => r.Currency).ToListAsync();
        var today = DateTime.Today;
        var contracts = await _db.Contracts.AsNoTracking().Include(c => c.Vendor).Where(c => c.Status == ContractStatus.Active && c.ForeignCurrency != null && c.ForeignAmount != null && c.ExchangeRateAtSigning != null).ToListAsync();
        var exposures = new List<FxExposure>();
        foreach (var c in contracts) exposures.Add(Fx.Exposure(c, await Fx.PaidRatioAsync(_db, c), Fx.Pick(all, c.ForeignCurrency!, today), today));
        ViewBag.Exposures = exposures; ViewBag.Currency = currency;
        ViewBag.Latest = all.GroupBy(r => r.Currency).Select(g => g.OrderByDescending(r => r.Date).First()).OrderBy(r => r.Currency).ToList();
        ViewBag.CanEdit = User.IsAdmin() || User.IsInRole(AppRoles.Accountant) || User.IsPurchasing();
        ViewData["Title"] = "Tỷ giá & rủi ro ngoại tệ";
        return View(string.IsNullOrEmpty(currency) ? all.Take(200).ToList() : all.Where(r => r.Currency == currency).Take(200).ToList());
    }

    [Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Accountant)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(string? currency, DateTime? date, decimal rate, string? source)
    {
        currency = (currency ?? "").Trim().ToUpperInvariant();
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Index)); }
        if (!Fx.ValidCode(currency)) return Back(I18n.T("Mã ngoại tệ gồm 3 chữ cái (VD: USD, EUR), không phải VND."));
        if (rate <= 0 || rate > 10_000_000) return Back(I18n.T("Tỷ giá phải lớn hơn 0."));
        var d = (date ?? DateTime.Today).Date;
        if (d > DateTime.Today.AddDays(1)) return Back(I18n.T("Ngày áp dụng không được ở tương lai."));
        var ex = await _db.ExchangeRates.FirstOrDefaultAsync(r => r.Currency == currency && r.Date == d);
        if (ex == null) _db.ExchangeRates.Add(new ExchangeRate { Currency = currency, Date = d, Rate = Math.Round(rate, 4), Source = string.IsNullOrWhiteSpace(source) ? null : source.Trim() });
        else { ex.Rate = Math.Round(rate, 4); ex.Source = string.IsNullOrWhiteSpace(source) ? ex.Source : source.Trim(); }
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu tỷ giá {0} ngày {1}.", currency, d.ToDate());
        return Back();
    }

    [Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Accountant)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        await _db.ExchangeRates.Where(r => r.Id == id).ExecuteDeleteAsync();
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Tỷ giá áp dụng cho một ngày (gợi ý khi nhập tỷ giá khi ký hợp đồng)</summary>
    [HttpGet]
    public async Task<IActionResult> Rate(string currency, DateTime? date)
    {
        var r = Fx.Pick(await _db.ExchangeRates.AsNoTracking().Where(x => x.Currency == currency).ToListAsync(), currency, date ?? DateTime.Today);
        return r == null ? NotFound() : Json(new { rate = r.Rate, date = r.Date.ToString("yyyy-MM-dd") });
    }
}
