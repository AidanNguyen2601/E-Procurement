using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Ma trận Kraljic: phân loại nhóm hàng theo tác động chi tiêu và rủi ro nguồn cung, gợi ý chiến lược mua</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Approver + "," + AppRoles.Accountant)]
public class KraljicController : Controller
{
    private readonly KraljicService _svc; private readonly EProcDbContext _db;
    public KraljicController(KraljicService svc, EProcDbContext db) { _svc = svc; _db = db; }

    public async Task<IActionResult> Index(DateTime? from, DateTime? to)
    {
        var f = (from ?? new DateTime(DateTime.Today.Year, 1, 1)).Date; var t = (to ?? DateTime.Today).Date;
        if (t < f) (f, t) = (t, f);
        ViewBag.From = f; ViewBag.To = t; ViewBag.CanEdit = User.IsPurchasing();
        ViewData["Title"] = "Ma trận Kraljic";
        return View(await _svc.AnalyzeAsync(f, t));
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetOverride(string category, KraljicQuadrant quadrant, string? note, DateTime? from, DateTime? to)
    {
        var back = RedirectToAction(nameof(Index), new { from, to });
        if (string.IsNullOrWhiteSpace(category) || !Enum.IsDefined(quadrant)) return BadRequest();
        if (KraljicRules.ValidateOverride(note) is string err) { TempData["Error"] = I18n.T(err); return back; }
        var o = await _db.KraljicOverrides.FirstOrDefaultAsync(x => x.CategoryName == category);
        if (o == null) _db.KraljicOverrides.Add(o = new KraljicOverride { CategoryName = category });
        o.Quadrant = quadrant; o.Note = note!.Trim(); o.SetById = User.GetUserId(); o.SetAt = DateTime.Now;
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã điều chỉnh phân loại của {0}.", category);
        return back;
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ClearOverride(string category, DateTime? from, DateTime? to)
    {
        await _db.KraljicOverrides.Where(x => x.CategoryName == category).ExecuteDeleteAsync();
        TempData["Success"] = I18n.T("Đã bỏ điều chỉnh, quay về phân loại tự tính.");
        return RedirectToAction(nameof(Index), new { from, to });
    }
}
