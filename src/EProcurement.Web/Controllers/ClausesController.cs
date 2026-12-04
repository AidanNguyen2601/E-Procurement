using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Thư viện điều khoản chuẩn của hợp đồng (pháp chế duyệt, người mua chèn vào hợp đồng)</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director)]
public class ClausesController : Controller
{
    private readonly EProcDbContext _db;
    public ClausesController(EProcDbContext db) => _db = db;

    public async Task<IActionResult> Index(bool inactive = false)
    {
        var q = _db.ClauseTemplates.AsNoTracking().AsQueryable();
        if (!inactive) q = q.Where(t => t.IsActive);
        ViewBag.Inactive = inactive; ViewBag.CanEdit = User.IsPurchasing();
        ViewBag.Usage = await _db.ContractClauses.GroupBy(c => c.TemplateId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key ?? 0, x => x.N);
        ViewData["Title"] = "Điều khoản chuẩn";
        return View(await q.OrderBy(t => t.Category).ThenBy(t => t.Code).ToListAsync());
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int id, string? code, string? title, string? category, string? text, ClauseRisk risk, bool isMandatory, bool isActive = true)
    {
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Index)); }
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(text)) return Back(I18n.T("Nhập mã, tên và nội dung điều khoản."));
        code = code.Trim().ToUpperInvariant();
        if (await _db.ClauseTemplates.AnyAsync(t => t.Code == code && t.Id != id)) return Back(I18n.T("Mã điều khoản đã tồn tại."));
        ClauseTemplate t;
        if (id == 0) { t = new ClauseTemplate(); _db.ClauseTemplates.Add(t); }
        else { t = await _db.ClauseTemplates.FindAsync(id) ?? throw new KeyNotFoundException(); if (ContractLifecycle.Differs(text, t)) t.Version++; }   // nội dung đổi → tăng phiên bản (hợp đồng đã chèn giữ bản cũ)
        t.Code = code; t.Title = title.Trim(); t.Category = string.IsNullOrWhiteSpace(category) ? "Chung" : category.Trim(); t.Text = text.Trim(); t.Risk = risk; t.IsMandatory = isMandatory; t.IsActive = isActive; t.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu điều khoản {0} (phiên bản {1}).", t.Code, t.Version);
        return Back();
    }
}
