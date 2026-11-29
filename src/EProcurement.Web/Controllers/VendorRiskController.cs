using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Giám sát rủi ro nhà cung cấp liên tục: điểm rủi ro từ hồ sơ pháp lý, đánh giá, giao hàng, phụ thuộc và tài chính; xu hướng theo thời gian</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class VendorRiskController : ProcControllerBase
{
    public VendorRiskController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    private async Task<List<(Vendor V, VendorRiskSnapshot S)>> LatestAsync()
    {
        var vendors = await Db.Vendors.AsNoTracking().OrderBy(v => v.Name).ToListAsync();
        if (!await Db.VendorRiskSnapshots.AnyAsync()) { await VendorRiskService.RefreshAsync(Db, DateTime.Now, true); }
        var snaps = (await Db.VendorRiskSnapshots.AsNoTracking().OrderByDescending(s => s.ComputedAt).ToListAsync()).GroupBy(s => s.VendorId).ToDictionary(g => g.Key, g => g.First());
        return vendors.Where(v => snaps.ContainsKey(v.Id)).Select(v => (v, snaps[v.Id])).OrderByDescending(x => x.Item2.Score).ThenBy(x => x.v.Name).ToList();
    }

    public async Task<IActionResult> Index(RiskLevel? level, string? q, bool xlsx = false)
    {
        var all = await LatestAsync();
        var rows = all.Where(x => (!level.HasValue || x.S.Level == level) && (string.IsNullOrWhiteSpace(q) || x.V.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || x.V.Code.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
        if (xlsx)
        {
            var t = new ReportTable
            {
                Title = "Rủi ro nhà cung cấp", Columns = { new("Mã"), new("Nhà cung cấp"), new("Trạng thái"), new("Điểm rủi ro", ColumnKind.Number), new("Mức"), new("Yếu tố chính") },
                Rows = rows.Select(x => new object?[] { x.V.Code, x.V.Name, x.V.Status.GetDisplayName(), x.S.Score, x.S.Level.GetDisplayName(), string.Join("; ", VendorRiskService.Parse(x.S.Factors).Select(f => $"{f.Label} (+{f.Points:0.#})")) }).ToList()
            };
            return File(XlsxWriter.Write("Rủi ro nhà cung cấp " + DateTime.Today.ToString("yyyyMMdd"), null, new[] { t }), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"rui-ro-ncc-{DateTime.Today:yyyyMMdd}.xlsx");
        }
        ViewBag.Counts = all.GroupBy(x => x.S.Level).ToDictionary(g => g.Key, g => g.Count());
        ViewBag.Level = level; ViewBag.Q = q; ViewBag.Pending = await Db.VendorFinancials.CountAsync(f => f.Status == VendorFinancialStatus.Declared);
        ViewData["Title"] = "Rủi ro nhà cung cấp";
        return View(rows);
    }

    public async Task<IActionResult> Details(int id)
    {
        var v = await Db.Vendors.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id); if (v == null) return NotFound();
        var inputs = await VendorRiskService.LoadInputsAsync(Db, new[] { v }, DateTime.Today);
        ViewBag.Live = VendorRisk.Score(inputs[id], DateTime.Today); ViewBag.Input = inputs[id];
        ViewBag.History = await Db.VendorRiskSnapshots.AsNoTracking().Where(s => s.VendorId == id).OrderByDescending(s => s.ComputedAt).Take(24).ToListAsync();
        ViewBag.Financials = await Db.VendorFinancials.AsNoTracking().Include(f => f.VerifiedBy).Where(f => f.VendorId == id).OrderByDescending(f => f.Year).ToListAsync();
        ViewData["Title"] = "Rủi ro: " + v.Name;
        return View(v);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Recalculate()
    {
        var changes = await VendorRiskService.RefreshAsync(Db, DateTime.Now, true);
        TempData["Success"] = I18n.T("Đã chấm lại rủi ro tất cả nhà cung cấp; {0} NCC mới lên mức Cao / Nghiêm trọng.", changes.Count);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Xác minh / từ chối chỉ tiêu tài chính do NCC kê khai (đối chiếu báo cáo tài chính đính kèm trong hồ sơ NCC)</summary>
    [Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Accountant)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyFinancial(int id, int financialId, bool accept, string? note)
    {
        var f = await Db.VendorFinancials.FirstOrDefaultAsync(x => x.Id == financialId && x.VendorId == id); if (f == null) return NotFound();
        if (!accept && string.IsNullOrWhiteSpace(note)) { TempData["Error"] = I18n.T("Nhập lý do không chấp nhận."); return RedirectToAction(nameof(Details), new { id }); }
        f.Status = accept ? VendorFinancialStatus.Verified : VendorFinancialStatus.Rejected; f.Note = string.IsNullOrWhiteSpace(note) ? f.Note : note.Trim(); f.VerifiedById = Me; f.VerifiedAt = DateTime.Now;
        await Db.SaveChangesAsync();
        await VendorRiskService.RefreshAsync(Db, DateTime.Now);
        TempData["Success"] = accept ? I18n.T("Đã xác minh báo cáo tài chính {0}.", f.Year) : I18n.T("Đã đánh dấu không chấp nhận.");
        return RedirectToAction(nameof(Details), new { id });
    }
}
