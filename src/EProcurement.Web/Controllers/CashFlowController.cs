using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Dự báo dòng tiền chi và cơ hội hưởng chiết khấu thanh toán sớm</summary>
[Authorize(Roles = AppRoles.Finance + "," + AppRoles.Director)]
public class CashFlowController : Controller
{
    private readonly CashFlowService _svc; private readonly SettingsStore _store; private readonly ProcurementSettings _s; private readonly EProcDbContext _db;
    public CashFlowController(CashFlowService svc, SettingsStore store, IOptions<ProcurementSettings> s, EProcDbContext db) { _svc = svc; _store = store; _s = s.Value; _db = db; }

    public async Task<IActionResult> Index(int weeks = 8)
    {
        weeks = Math.Clamp(weeks, 2, 26);
        var today = DateTime.Today; var cost = (await _store.WorkflowAsync(_s)).CostOfFunds;
        var items = await _svc.ItemsAsync(today);
        var (open, missed) = await _svc.DiscountsAsync(today, cost);
        var (earned, pending) = await CashFlowCapture.LoadAsync(_db, today);
        ViewBag.Earned = earned; ViewBag.Pending = pending;
        ViewBag.Weeks = weeks; ViewBag.Cost = cost; ViewBag.Open = open; ViewBag.Missed = missed;
        ViewBag.Buckets = CashFlowRules.Forecast(items, today, weeks);
        ViewBag.Items = items.OrderBy(i => i.Date).Take(40).ToList();
        ViewData["Title"] = "Dòng tiền chi & chiết khấu thanh toán sớm";
        return View();
    }

    /// <summary>Đặt / xóa điều khoản chiết khấu riêng của hóa đơn (ghi đè mặc định của NCC)</summary>
    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetInvoiceTerm(int id, decimal? percent, int? days, bool clear)
    {
        var inv = await _db.Invoices.FindAsync(id); if (inv == null) return NotFound();
        if (inv.Status == InvoiceStatus.Paid) { TempData["Error"] = I18n.T("Hóa đơn đã thanh toán."); return RedirectToAction("Details", "Invoices", new { id }); }
        if (clear) { inv.EarlyDiscountPercent = null; inv.EarlyDiscountDays = null; }
        else
        {
            if (percent is null or < 0 or >= 20 || days is null or < 1 or > 365) { TempData["Error"] = I18n.T("Nhập chiết khấu từ 0 đến dưới 20% và số ngày từ 1 đến 365."); return RedirectToAction("Details", "Invoices", new { id }); }
            inv.EarlyDiscountPercent = percent; inv.EarlyDiscountDays = days;
        }
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã cập nhật điều khoản chiết khấu của hóa đơn.");
        return RedirectToAction("Details", "Invoices", new { id });
    }
}
