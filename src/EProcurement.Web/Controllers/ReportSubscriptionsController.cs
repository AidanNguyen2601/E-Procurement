using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Báo cáo gửi email theo lịch: mỗi người tự đăng ký, quản lý đăng ký của mình (Quản trị thấy tất cả)</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class ReportSubscriptionsController : ProcControllerBase
{
    public ReportSubscriptionsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    private ICurrentEntity Cur => HttpContext.RequestServices.GetRequiredService<ICurrentEntity>();

    public async Task<IActionResult> Index()
    {
        var q = Db.ReportSubscriptions.AsNoTracking().Include(s => s.User).AsQueryable();
        if (!User.IsAdmin()) q = q.Where(s => s.UserId == Me);
        ViewBag.Email = (await Db.Users.AsNoTracking().Where(u => u.Id == Me).Select(u => u.Email).FirstOrDefaultAsync()) ?? "";
        ViewBag.Companies = await Db.LegalEntities.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Name);
        return View(await q.OrderBy(s => s.UserId != Me).ThenBy(s => s.ReportKey).ThenBy(s => s.Id).ToListAsync());
    }

    public async Task<IActionResult> Create(string? key)
    {
        var s = new ReportSubscription { ReportKey = StandardReports.All.Any(r => r.Key == key) ? key! : StandardReports.All[0].Key };
        await LoadAsync();
        return View("Form", s);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ReportSubscription m)
    {
        var s = new ReportSubscription { UserId = Me, CompanyId = Cur.All ? 0 : Cur.Id ?? 0, CreatedAt = DateTime.Now };
        return await SaveAsync(s, m, true);
    }

    public async Task<IActionResult> Edit(int id)
    {
        var s = await OwnAsync(id);
        if (s == null) return NotFound();
        await LoadAsync();
        return View("Form", s);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ReportSubscription m)
    {
        var s = await OwnAsync(id);
        return s == null ? NotFound() : await SaveAsync(s, m, false);
    }

    private async Task<IActionResult> SaveAsync(ReportSubscription s, ReportSubscription m, bool create)
    {
        if (StandardReports.All.All(r => r.Key != m.ReportKey)) ModelState.AddModelError(nameof(m.ReportKey), I18n.T("Chọn báo cáo."));
        if (!Enum.IsDefined(m.Frequency) || !Enum.IsDefined(m.Period)) ModelState.AddModelError(string.Empty, I18n.T("Lịch gửi không hợp lệ."));
        if (m.Hour is < 0 or > 23) ModelState.AddModelError(nameof(m.Hour), I18n.T("Giờ gửi từ 0 đến 23."));
        if (m.Frequency == ReportFrequency.Weekly && m.DayOfWeek is < 0 or > 6) ModelState.AddModelError(nameof(m.DayOfWeek), I18n.T("Chọn thứ trong tuần."));
        if (m.Frequency == ReportFrequency.Monthly && m.DayOfMonth is < 1 or > 28) ModelState.AddModelError(nameof(m.DayOfMonth), I18n.T("Ngày gửi trong tháng từ 1 đến 28."));
        var email = await Db.Users.Where(u => u.Id == s.UserId).Select(u => u.Email).FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(email)) ModelState.AddModelError(string.Empty, I18n.T("Tài khoản chưa có email. Cập nhật email ở Hồ sơ cá nhân trước khi đăng ký."));
        if (!ModelState.IsValid) { await LoadAsync(); return View("Form", m); }

        s.ReportKey = m.ReportKey; s.Frequency = m.Frequency; s.DayOfWeek = m.DayOfWeek; s.DayOfMonth = m.DayOfMonth; s.Hour = m.Hour; s.Period = m.Period;
        s.Department = string.IsNullOrWhiteSpace(m.Department) ? null : m.Department.Trim(); s.AttachExcel = m.AttachExcel; s.IsActive = m.IsActive; s.Language = m.Language == I18n.EnCode ? I18n.EnCode : null;
        if (create) Db.ReportSubscriptions.Add(s); else { s.FailedRuns = 0; s.LastError = null; }
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu. Báo cáo gửi {0}.", ReportSchedule.Describe(s));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        var s = await OwnAsync(id);
        if (s == null) return NotFound();
        s.IsActive = !s.IsActive; s.FailedRuns = 0; s.LastError = null;
        if (s.IsActive) s.CreatedAt = DateTime.Now;   // bật lại không bù các kỳ đã qua
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var s = await OwnAsync(id);
        if (s == null) return NotFound();
        Db.ReportSubscriptions.Remove(s);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã xóa đăng ký.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Gửi ngay một thư thử cho chính người đăng ký (không tính vào lịch)</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SendNow(int id)
    {
        var s = await OwnAsync(id);
        if (s == null) return NotFound();
        if (s.UserId != Me) return Forbid();
        try
        {
            var error = await ReportMailer.SendAsync(HttpContext.RequestServices, s, DateTime.Now);
            if (error == null) TempData["Success"] = I18n.T("Đã gửi thử tới email của bạn.");
            else TempData["Error"] = I18n.T("Không gửi được: ") + I18n.T(error);
        }
        catch (Exception ex) { TempData["Error"] = I18n.T("Không gửi được: ") + ex.GetBaseException().Message; }
        return RedirectToAction(nameof(Index));
    }

    private Task<ReportSubscription?> OwnAsync(int id) =>
        Db.ReportSubscriptions.FirstOrDefaultAsync(s => s.Id == id && (s.UserId == Me || User.IsAdmin()));

    private async Task LoadAsync()
    {
        ViewBag.Reports = StandardReports.All;
        var tree = OrgUnits.Flatten(await Db.OrgUnits.AsNoTracking().ToListAsync());
        ViewBag.Departments = tree.Select(n => new SelectListItem(new string(' ', n.Depth * 3) + n.Unit.Name, n.Unit.Name)).ToList();
    }
}
