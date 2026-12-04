using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Theo dõi tiết kiệm có căn cứ: đường cơ sở → giá chọn → Kế toán xác nhận → thực hiện khi gói hoàn tất</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class SavingsController : ProcControllerBase
{
    private readonly SettingsStore _store;
    public SavingsController(EProcDbContext db, IOptions<ProcurementSettings> s, SettingsStore store) : base(db, s) => _store = store;

    private bool CanValidate => User.IsAdmin() || User.IsInRole(AppRoles.Director) || User.IsInRole(AppRoles.Accountant);

    private static ReportTable Breakdown(string title, string firstCol, IEnumerable<SavingsEntry> entries, Func<SavingsEntry, string> key, bool chart = true, bool byMonth = false)
    {
        var rows = entries.GroupBy(key).Select(g =>
        {
            var t = Savings.Totals(g);
            return (Key: g.Key, T: t);
        }).ToList();
        rows = byMonth ? rows.OrderBy(r => r.Key).ToList() : rows.OrderByDescending(r => r.T.Identified).ToList();
        var all = Savings.Totals(entries);
        return new ReportTable
        {
            Title = title, Width = 6, Chart = chart ? (byMonth ? ChartKind.Column : ChartKind.Bar) : ChartKind.None, ChartLabel = 0, ChartValue = 2,
            Columns = { new(firstCol), new("Số khoản", ColumnKind.Number), new("Tiết kiệm ghi nhận", ColumnKind.Money), new("Tỷ lệ so cơ sở", ColumnKind.Percent), new("Đã xác nhận", ColumnKind.Money), new("Đã thực hiện", ColumnKind.Money), new("Chi vượt cơ sở", ColumnKind.Money) },
            Rows = rows.Select(r => new object?[] { r.Key, r.T.Count, r.T.Identified, r.T.Pct, r.T.Validated, r.T.Realized, r.T.Overrun }).ToList(),
            Totals = new object?[] { "Tổng cộng", all.Count, all.Identified, all.Pct, all.Validated, all.Realized, all.Overrun }
        };
    }

    public async Task<IActionResult> Index(int? year, SavingsStatus? status, bool csv = false)
    {
        var y = year ?? DateTime.Today.Year;
        if (!await Db.SavingsEntries.AnyAsync(e => e.IsAuto)) await Savings.SyncAsync(Db, Me); // lần đầu: nạp từ các gói đã chọn nhà thầu
        var all = await Db.SavingsEntries.AsNoTracking().Include(e => e.ValidatedBy).Where(e => e.RecognizedAt.Year == y).OrderByDescending(e => e.RecognizedAt).ThenByDescending(e => e.Id).ToListAsync();
        var active = all.Where(Savings.IsActive).ToList();
        var settings = await _store.GetAsync(SettingsStore.Savings, () => new SavingsSettings());
        var totals = Savings.Totals(all);
        var target = Savings.TargetFor(settings, y);
        var tables = new List<ReportTable>
        {
            Breakdown("Theo tháng ghi nhận", "Tháng", active, e => e.RecognizedAt.ToString("yyyy-MM"), byMonth: true),
            Breakdown("Theo loại tiết kiệm", "Loại", active, e => e.Type.GetDisplayName()),
            Breakdown("Theo hình thức lựa chọn", "Hình thức", active, e => e.Method?.GetDisplayName() ?? "—"),
            Breakdown("Theo phòng ban", "Phòng ban", active, e => string.IsNullOrEmpty(e.Department) ? "—" : e.Department),
            Breakdown("Theo nhóm hàng / lĩnh vực", "Nhóm", active, e => string.IsNullOrEmpty(e.CategoryName) ? "—" : e.CategoryName),
        };
        if (csv)
        {
            var bytes = XlsxWriter.Write(I18n.T("Theo dõi tiết kiệm") + " " + y, null, tables.Append(new ReportTable
            {
                Title = "Danh sách khoản tiết kiệm", Columns = { new("Ngày"), new("Nội dung"), new("Loại"), new("Phòng ban"), new("Nhóm"), new("Cơ sở", ColumnKind.Money), new("Giá mới", ColumnKind.Money), new("Tiết kiệm", ColumnKind.Money), new("Trạng thái"), new("Thực hiện", ColumnKind.Money) },
                Rows = all.Select(e => new object?[] { e.RecognizedAt, e.Title, e.Type.GetDisplayName(), e.Department, e.CategoryName, e.Baseline, e.NewAmount, e.Identified, e.Status.GetDisplayName(), e.Realized }).ToList()
            }));
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"tiet-kiem-{y}.xlsx");
        }
        ViewBag.Year = y; ViewBag.Status = status; ViewBag.Totals = totals; ViewBag.Target = target; ViewBag.Tables = tables;
        ViewBag.CanValidate = CanValidate; ViewBag.Purchasing = User.IsPurchasing();
        ViewBag.Years = await Db.SavingsEntries.Select(e => e.RecognizedAt.Year).Distinct().OrderByDescending(x => x).ToListAsync();
        ViewData["Title"] = "Theo dõi tiết kiệm";
        return View(status.HasValue ? all.Where(e => e.Status == status).ToList() : all);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Sync()
    {
        var r = await Savings.SyncAsync(Db, Me);
        TempData["Success"] = I18n.T("Đã cập nhật từ các gói: {0} khoản mới, {1} cập nhật, {2} chuyển \"đã thực hiện\".", r.Created, r.Updated, r.Realized);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Validate(int id, bool approve, string? comment)
    {
        if (!CanValidate) return Forbid();
        var e = await Db.SavingsEntries.FindAsync(id);
        if (e == null) return NotFound();
        if (e.Status != SavingsStatus.Identified) { TempData["Error"] = I18n.T("Khoản này không còn ở trạng thái chờ xác nhận."); return RedirectToAction(nameof(Index), new { year = e.RecognizedAt.Year }); }
        if (!approve && string.IsNullOrWhiteSpace(comment)) { TempData["Error"] = I18n.T("Nhập lý do loại bỏ."); return RedirectToAction(nameof(Index), new { year = e.RecognizedAt.Year }); }
        e.Status = approve ? SavingsStatus.Validated : SavingsStatus.Rejected; e.ValidatedById = Me; e.ValidatedAt = DateTime.Now;
        if (!string.IsNullOrWhiteSpace(comment)) e.Note = comment.Trim();
        await Db.SaveChangesAsync();
        TempData["Success"] = approve ? I18n.T("Đã xác nhận khoản tiết kiệm.") : I18n.T("Đã loại bỏ khoản tiết kiệm.");
        return RedirectToAction(nameof(Index), new { year = e.RecognizedAt.Year });
    }

    /// <summary>Điều chỉnh đường cơ sở (khi dự toán chưa phản ánh giá thị trường): chỉ khi chưa xác nhận; phải nêu căn cứ</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Rebase(int id, decimal baseline, string? basis)
    {
        var e = await Db.SavingsEntries.FindAsync(id);
        if (e == null) return NotFound();
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Index), new { year = e.RecognizedAt.Year }); }
        if (e.Status != SavingsStatus.Identified) return Back(I18n.T("Chỉ điều chỉnh đường cơ sở khi khoản chưa được xác nhận."));
        if (baseline <= 0) return Back(I18n.T("Đường cơ sở phải lớn hơn 0."));
        if (string.IsNullOrWhiteSpace(basis)) return Back(I18n.T("Nêu căn cứ đường cơ sở mới (giá mua kỳ trước, báo giá thị trường, ngân hàng giá…)."));
        e.Baseline = Math.Round(baseline, 0); e.BaselineBasis = basis.Trim().Length > 250 ? basis.Trim()[..250] : basis.Trim(); e.IsAuto = false; // đã chỉnh tay: đồng bộ không ghi đè
        await Db.SaveChangesAsync();
        return Back();
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddManual(string? title, SavingsType type, string? department, string? category, decimal baseline, decimal newAmount, string? basis, DateTime? date)
    {
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Index), new { year = (date ?? DateTime.Today).Year }); }
        if (string.IsNullOrWhiteSpace(title)) return Back(I18n.T("Nhập nội dung khoản tiết kiệm."));
        if (baseline <= 0 || newAmount < 0) return Back(I18n.T("Đường cơ sở phải > 0 và giá mới không âm."));
        if (string.IsNullOrWhiteSpace(basis)) return Back(I18n.T("Nêu căn cứ đường cơ sở."));
        Db.SavingsEntries.Add(new SavingsEntry
        {
            Title = title.Trim(), Type = type, Department = string.IsNullOrWhiteSpace(department) ? null : department.Trim(), CategoryName = string.IsNullOrWhiteSpace(category) ? null : category.Trim(),
            Baseline = Math.Round(baseline, 0), NewAmount = Math.Round(newAmount, 0), BaselineBasis = basis.Trim(), RecognizedAt = (date ?? DateTime.Today).Date, CreatedById = Me
        });
        await Db.SaveChangesAsync();
        return Back();
    }

    [Authorize(Roles = AppRoles.Director + "," + AppRoles.Admin)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetTarget(int year, decimal target)
    {
        if (target < 0) { TempData["Error"] = I18n.T("Mục tiêu không được âm."); return RedirectToAction(nameof(Index), new { year }); }
        var s = await _store.GetAsync(SettingsStore.Savings, () => new SavingsSettings());
        s.AnnualTargets[year] = Math.Round(target, 0);
        await _store.SaveAsync(SettingsStore.Savings, s);
        return RedirectToAction(nameof(Index), new { year });
    }
}
