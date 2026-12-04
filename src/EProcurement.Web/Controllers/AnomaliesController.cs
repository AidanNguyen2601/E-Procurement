using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Phát hiện bất thường tự động (chia nhỏ đơn hàng, NCC dùng chung thông tin, giá chào giống nhau, tập trung NCC…) để kiểm soát nội bộ rà soát</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class AnomaliesController : ProcControllerBase
{
    public AnomaliesController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(int months = 12, AnomalySeverity? severity = null, string? rule = null, bool xlsx = false, bool showReviewed = false)
    {
        months = Math.Clamp(months, 1, 60);
        var all = AnomalyRules.Detect(await AnomalyRules.LoadAsync(Db, DateTime.Today.AddMonths(-months), Settings.PoApprovalThreshold));
        var reviews = await Db.AnomalyReviews.AsNoTracking().Include(r => r.ReviewedBy).ToDictionaryAsync(r => r.Key);
        ViewBag.Reviews = reviews; ViewBag.ShowReviewed = showReviewed; ViewBag.CanReview = CanReview;
        ViewBag.ReviewedCount = all.Count(a => reviews.ContainsKey(a.Key));
        if (!showReviewed) all = all.Where(a => !reviews.ContainsKey(a.Key)).ToList();
        var rows = all.Where(a => (!severity.HasValue || a.Severity == severity) && (string.IsNullOrEmpty(rule) || a.Rule == rule)).ToList();
        if (xlsx)
        {
            var t = new ReportTable
            {
                Title = "Phát hiện bất thường",
                Columns = { new("Mức"), new("Loại"), new("Nội dung"), new("Chi tiết"), new("Giá trị", ColumnKind.Money), new("Ngày", ColumnKind.Date) },
                Rows = rows.Select(a => new object?[] { a.Severity.GetDisplayName(), AnomalyRules.Labels.GetValueOrDefault(a.Rule, a.Rule), a.Title, a.Detail, a.Amount, a.At }).ToList()
            };
            return File(XlsxWriter.Write("Bat thuong " + DateTime.Today.ToString("yyyyMMdd"), null, new[] { t }), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"bat-thuong-{DateTime.Today:yyyyMMdd}.xlsx");
        }
        ViewBag.BySeverity = all.GroupBy(a => a.Severity).ToDictionary(g => g.Key, g => g.Count());
        ViewBag.ByRule = all.GroupBy(a => a.Rule).ToDictionary(g => g.Key, g => g.Count());
        ViewBag.Months = months; ViewBag.Severity = severity; ViewBag.Rule = rule; ViewBag.Threshold = Settings.PoApprovalThreshold;
        ViewData["Title"] = "Phát hiện bất thường";
        return View(rows);
    }

    private bool CanReview => User.IsAdmin() || User.IsInRole(AppRoles.Director) || User.IsInRole(AppRoles.Accountant);

    /// <summary>Ghi kết quả rà soát một dấu hiệu (Giám đốc / Kế toán / Quản trị – người mua không tự rà soát dấu hiệu của chính mình)</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(string key, string rule, string title, AnomalyOutcome outcome, string? note, int months = 12)
    {
        if (!CanReview) return Forbid();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 40) return BadRequest();
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length < 5) { TempData["Error"] = I18n.T("Ghi kết quả rà soát (ít nhất 5 ký tự)."); return RedirectToAction(nameof(Index), new { months }); }
        if (await Db.AnomalyReviews.AnyAsync(r => r.Key == key)) { TempData["Error"] = I18n.T("Dấu hiệu này đã được rà soát."); return RedirectToAction(nameof(Index), new { months }); }
        Db.AnomalyReviews.Add(new AnomalyReview
        {
            Key = key, Rule = (rule ?? "")[..Math.Min(60, (rule ?? "").Length)], Title = (title ?? "")[..Math.Min(300, (title ?? "").Length)],
            Outcome = outcome, Note = note.Trim()[..Math.Min(500, note.Trim().Length)], ReviewedById = Me
        });
        if (outcome == AnomalyOutcome.Confirmed)
            foreach (var uid in await Db.Users.Where(u => u.IsActive && u.Role == AppRoles.Director && u.Id != Me).Select(u => u.Id).ToListAsync())
                Db.Notifications.Add(new Notification { UserId = uid, Kind = NotificationKind.Warning, Title = "Xác nhận có vi phạm: " + title, Message = note.Trim(), Url = "/Anomalies?showReviewed=true", CreatedAt = DateTime.Now });
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã ghi nhận kết quả rà soát.");
        return RedirectToAction(nameof(Index), new { months });
    }
}
