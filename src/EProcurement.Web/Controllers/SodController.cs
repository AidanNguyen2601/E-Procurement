using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Ma trận phân tách nhiệm vụ (SoD): Quản trị cấu hình từng quy tắc Tắt / Cảnh báo / Chặn; Giám đốc, Kế toán xem báo cáo vi phạm</summary>
[Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class SodController : ProcControllerBase
{
    private readonly SettingsStore _store;
    public SodController(EProcDbContext db, IOptions<ProcurementSettings> s, SettingsStore store) : base(db, s) => _store = store;

    public async Task<IActionResult> Index(int months = 12, string? rule = null, bool xlsx = false)
    {
        months = Math.Clamp(months, 1, 60);
        var settings = await Sod.SettingsAsync(_store);
        var all = Sod.Evaluate(await Sod.LoadAsync(Db, DateTime.Today.AddMonths(-months)), settings);
        var rows = string.IsNullOrEmpty(rule) ? all : all.Where(v => v.Rule == rule).ToList();
        if (xlsx)
        {
            var t = new ReportTable
            {
                Title = "Vi phạm phân tách nhiệm vụ",
                Columns = { new("Quy tắc"), new("Chứng từ"), new("Người vi phạm"), new("Ngày", ColumnKind.Date), new("Chi tiết"), new("Chế độ") },
                Rows = rows.Select(v => new object?[] { Sod.Def(v.Rule)?.Label, v.DocNumber, v.UserName, v.At, v.Detail, v.Mode.GetDisplayName() }).ToList()
            };
            return File(XlsxWriter.Write("Vi pham SoD " + DateTime.Today.ToString("yyyyMMdd"), null, new[] { t }), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"vi-pham-sod-{DateTime.Today:yyyyMMdd}.xlsx");
        }
        ViewBag.Settings = settings; ViewBag.Counts = all.GroupBy(v => v.Rule).ToDictionary(g => g.Key, g => g.Count());
        ViewBag.Months = months; ViewBag.Rule = rule; ViewBag.IsAdmin = User.IsAdmin();
        ViewBag.TopUsers = all.GroupBy(v => v.UserName).Select(g => (g.Key, g.Count())).OrderByDescending(x => x.Item2).Take(5).ToList();
        ViewData["Title"] = "Phân tách nhiệm vụ (SoD)";
        return View(rows);
    }

    [Authorize(Roles = AppRoles.Admin)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(Dictionary<string, SodMode> modes)
    {
        var s = new SodSettings
        {
            Rules = Sod.Defs.Select(d => new SodRuleSetting { Key = d.Key, Mode = modes.TryGetValue(d.Key, out var m) && Enum.IsDefined(m) ? (m == SodMode.Block && !d.CanBlock ? SodMode.Warn : m) : d.Default }).ToList()
        };
        await _store.SaveAsync(SettingsStore.Sod, s);
        TempData["Success"] = I18n.T("Đã lưu ma trận phân tách nhiệm vụ.");
        return RedirectToAction(nameof(Index));
    }
}
