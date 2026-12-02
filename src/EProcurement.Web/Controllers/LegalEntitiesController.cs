using System.ComponentModel.DataAnnotations;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Chuyển pháp nhân đang làm việc (mọi người dùng nội bộ); Quản trị khai báo pháp nhân; người dùng cấp tập đoàn xem báo cáo hợp nhất</summary>
public class LegalEntitiesController : Controller
{
    private readonly EProcDbContext _db;
    private readonly CurrentEntity _cur;
    public LegalEntitiesController(EProcDbContext db, CurrentEntity cur) { _db = db; _cur = cur; }

    public class Row { public LegalEntity Entity { get; set; } = null!; public int Users { get; set; } public int Docs { get; set; } public int Overrides { get; set; } }

    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Index()
    {
        var list = await _db.LegalEntities.AsNoTracking().OrderBy(e => e.Id).ToListAsync();
        var users = await _db.UserEntities.GroupBy(x => x.CompanyId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var pr = await _db.PurchaseRequests.IgnoreQueryFilters().GroupBy(x => x.CompanyId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var po = await _db.PurchaseOrders.IgnoreQueryFilters().GroupBy(x => x.CompanyId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var settings = await _db.AppSettings.AsNoTracking().Select(s => s.Key).Where(k => k.Contains("@")).ToListAsync();
        var lim = await _db.ApprovalLimits.IgnoreQueryFilters().Where(l => l.CompanyId != 0).GroupBy(l => l.CompanyId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        ViewData["Title"] = "Pháp nhân của tập đoàn";
        return View(list.Select(e => new Row
        {
            Entity = e, Users = users.GetValueOrDefault(e.Id), Docs = pr.GetValueOrDefault(e.Id) + po.GetValueOrDefault(e.Id),
            Overrides = settings.Count(k => k.EndsWith("@" + e.Id)) + lim.GetValueOrDefault(e.Id),
        }).ToList());
    }

    /// <summary>Nạp dữ liệu mẫu holding: hai pháp nhân ABC, XYZ có phòng ban, ngân sách, đề nghị, đơn hàng và người dùng riêng</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> LoadSample()
    {
        var n = await Data.SampleHolding.LoadAsync(_db, HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Identity.IPasswordHasher<AppUser>>());
        TempData[n > 0 ? "Success" : "Error"] = n > 0 ? I18n.T("Đã nạp dữ liệu mẫu holding: {0} chứng từ cho pháp nhân ABC, XYZ (tài khoản abc.buyer, xyz.buyer… mật khẩu Abc@123).", n) : I18n.T("Dữ liệu mẫu holding đã có hoặc chưa đủ nhà cung cấp / hàng hóa mẫu.");
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = AppRoles.Admin)]
    public IActionResult Create() { ViewData["Title"] = "Thêm pháp nhân"; return View("Form", new LegalEntity { UseCodeInNumber = true }); }

    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Edit(int id)
    {
        var e = await _db.LegalEntities.FindAsync(id);
        if (e == null) return NotFound();
        ViewData["Title"] = "Sửa pháp nhân " + e.Code;
        return View("Form", e);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Save(LegalEntity m)
    {
        m.Code = (m.Code ?? "").Trim().ToUpperInvariant(); m.Name = (m.Name ?? "").Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(m.Code, "^[A-Z0-9]{2,10}$")) ModelState.AddModelError(nameof(m.Code), I18n.T("Mã pháp nhân 2–10 chữ hoặc số, không dấu."));
        if (await _db.LegalEntities.AnyAsync(x => x.Code == m.Code && x.Id != m.Id)) ModelState.AddModelError(nameof(m.Code), I18n.T("Mã pháp nhân đã tồn tại."));
        if (m.Id == LegalEntities.RootId && !m.IsActive) ModelState.AddModelError(nameof(m.IsActive), I18n.T("Không ngừng hoạt động pháp nhân gốc."));
        if (!ModelState.IsValid) { ViewData["Title"] = m.Id == 0 ? "Thêm pháp nhân" : "Sửa pháp nhân " + m.Code; return View("Form", m); }
        LegalEntity e;
        if (m.Id == 0) { e = new LegalEntity(); _db.LegalEntities.Add(e); }
        else { e = await _db.LegalEntities.FindAsync(m.Id) ?? throw new InvalidOperationException(); }
        e.Code = m.Code; e.Name = m.Name; e.TaxCode = m.TaxCode?.Trim(); e.Address = m.Address?.Trim(); e.Phone = m.Phone?.Trim(); e.Representative = m.Representative?.Trim();
        e.IsActive = m.IsActive; e.IsHolding = m.IsHolding; e.UseCodeInNumber = m.UseCodeInNumber; e.Note = m.Note?.Trim();
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu pháp nhân {0}.", e.Code);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Xóa mọi cấu hình ghi đè riêng của pháp nhân (cấu hình hệ thống và hạn mức phê duyệt) để quay về mặc định tập đoàn</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> ClearOverrides(int id)
    {
        var suffix = "@" + id;
        var rows = await _db.AppSettings.Where(s => s.Key.EndsWith(suffix)).ToListAsync();
        _db.AppSettings.RemoveRange(rows);
        var lim = await _db.ApprovalLimits.IgnoreQueryFilters().Where(l => l.CompanyId == id).ToListAsync();
        _db.ApprovalLimits.RemoveRange(lim);
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã xóa {0} cấu hình riêng của pháp nhân – quay về mặc định tập đoàn.", rows.Count + lim.Count);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Chuyển pháp nhân đang làm việc (hoặc xem hợp nhất với người dùng cấp tập đoàn); lưu bằng cookie rồi kiểm tra lại mỗi yêu cầu</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Switch(string id, string? returnUrl)
    {
        if (_cur.Resolved && (id == LegalEntities.AllValue ? _cur.IsGroupLevel : int.TryParse(id, out var n) && _cur.Allowed.Any(e => e.Id == n)))
            Response.Cookies.Append(LegalEntities.Cookie, id, new CookieOptions { Expires = DateTimeOffset.Now.AddYears(1), HttpOnly = true, SameSite = SameSiteMode.Lax, IsEssential = true });
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }

    public class ConsolidatedRow
    {
        public LegalEntity Entity { get; set; } = null!;
        public int Requests { get; set; } public decimal RequestValue { get; set; }
        public int Packages { get; set; } public int Orders { get; set; } public decimal OrderValue { get; set; }
        public int Contracts { get; set; } public decimal ContractValue { get; set; }
        public decimal Paid { get; set; } public decimal Budget { get; set; } public decimal Savings { get; set; }
    }

    /// <summary>Báo cáo hợp nhất theo pháp nhân (người dùng cấp tập đoàn và Quản trị)</summary>
    public async Task<IActionResult> Consolidated(int? year)
    {
        if (!(_cur.IsGroupLevel || User.IsAdmin())) return Forbid();
        var y = year ?? DateTime.Today.Year; var from = new DateTime(y, 1, 1); var to = from.AddYears(1);
        var ents = await _db.LegalEntities.AsNoTracking().OrderBy(e => e.Id).ToListAsync();
        var pr = await _db.PurchaseRequestLines.IgnoreQueryFilters().Where(l => l.PurchaseRequest!.RequestDate >= from && l.PurchaseRequest.RequestDate < to && l.PurchaseRequest.Status != PrStatus.Draft && l.PurchaseRequest.Status != PrStatus.Cancelled && l.PurchaseRequest.Status != PrStatus.Rejected)
            .GroupBy(l => l.PurchaseRequest!.CompanyId).Select(g => new { g.Key, V = g.Sum(l => l.Quantity * l.EstimatedPrice), N = g.Select(l => l.PurchaseRequestId).Distinct().Count() }).ToDictionaryAsync(x => x.Key);
        var pk = await _db.ProcurementPackages.IgnoreQueryFilters().Where(p => p.CreatedAt >= from && p.CreatedAt < to && p.Status != PackageStatus.Cancelled).GroupBy(p => p.CompanyId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var po = await _db.PurchaseOrders.IgnoreQueryFilters().Where(p => p.OrderDate >= from && p.OrderDate < to && p.Status != PoStatus.Draft && p.Status != PoStatus.Cancelled).GroupBy(p => p.CompanyId).Select(g => new { g.Key, V = g.Sum(p => p.Total), N = g.Count() }).ToDictionaryAsync(x => x.Key);
        var ct = await _db.Contracts.IgnoreQueryFilters().Where(c => c.SignedDate >= from && c.SignedDate < to && c.Status != ContractStatus.Terminated).GroupBy(c => c.CompanyId).Select(g => new { g.Key, V = g.Sum(c => c.Value), N = g.Count() }).ToDictionaryAsync(x => x.Key);
        var paid = await _db.Payments.IgnoreQueryFilters().Where(p => p.Status == PaymentStatus.Paid && p.PaidAt >= from && p.PaidAt < to).GroupBy(p => p.CompanyId).Select(g => new { g.Key, V = g.Sum(p => p.NetAmount) }).ToDictionaryAsync(x => x.Key, x => x.V);
        var bud = await _db.Budgets.IgnoreQueryFilters().Where(b => b.Year == y).GroupBy(b => b.CompanyId).Select(g => new { g.Key, V = g.Sum(b => b.Amount) }).ToDictionaryAsync(x => x.Key, x => x.V);
        var sav = await _db.SavingsEntries.IgnoreQueryFilters().Where(s => s.CreatedAt >= from && s.CreatedAt < to && s.Status != SavingsStatus.Rejected).GroupBy(s => s.CompanyId).Select(g => new { g.Key, V = g.Sum(s => s.Baseline - s.NewAmount) }).ToDictionaryAsync(x => x.Key, x => x.V);
        ViewBag.Year = y;
        ViewData["Title"] = "Báo cáo hợp nhất theo pháp nhân";
        return View(ents.Select(e => new ConsolidatedRow
        {
            Entity = e,
            Requests = pr.TryGetValue(e.Id, out var a) ? a.N : 0, RequestValue = a?.V ?? 0,
            Packages = pk.GetValueOrDefault(e.Id),
            Orders = po.TryGetValue(e.Id, out var b) ? b.N : 0, OrderValue = b?.V ?? 0,
            Contracts = ct.TryGetValue(e.Id, out var c) ? c.N : 0, ContractValue = c?.V ?? 0,
            Paid = paid.GetValueOrDefault(e.Id), Budget = bud.GetValueOrDefault(e.Id), Savings = sav.GetValueOrDefault(e.Id),
        }).ToList());
    }
}
