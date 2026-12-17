using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Xuất bút toán sang phần mềm kế toán: hóa đơn mua vào, chi tiền (kèm phạt, chiết khấu, thuế khấu trừ), hóa đơn ghi có – theo đợt, không xuất trùng</summary>
[Authorize(Roles = AppRoles.Finance)]
public class AccountingController : Controller
{
    private readonly EProcDbContext _db;
    private readonly AccountingExportService _svc;
    private readonly SettingsStore _store;
    public AccountingController(EProcDbContext db, AccountingExportService svc, SettingsStore store) { _db = db; _svc = svc; _store = store; }

    public class Page
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public AccountingSettings Settings { get; set; } = new();
        public AccountingExportService.Preview Preview { get; set; } = new();
        public List<AccountingBatch> Batches { get; set; } = new();
    }

    private static (DateTime From, DateTime To) Range(DateTime? from, DateTime? to)
    {
        var t = (to ?? DateTime.Today).Date; var f = (from ?? new DateTime(t.Year, t.Month, 1)).Date;
        return f > t ? (t, f) : (f, t);
    }

    public async Task<IActionResult> Index(DateTime? from, DateTime? to)
    {
        var (f, t) = Range(from, to);
        ViewData["Title"] = "Xuất bút toán kế toán";
        return View(new Page
        {
            From = f, To = t, Settings = await _svc.SettingsAsync(), Preview = await _svc.BuildAsync(f, t),
            Batches = await _db.AccountingBatches.AsNoTracking().Include(b => b.CreatedBy).OrderByDescending(b => b.Id).Take(30).ToListAsync()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Settings(AccountingSettings model, DateTime? from, DateTime? to, bool reset)
    {
        if (reset) model = new AccountingSettings();
        foreach (var p in typeof(AccountingSettings).GetProperties().Where(p => p.PropertyType == typeof(string) && p.Name != nameof(AccountingSettings.CategoryAccounts) && p.Name != nameof(AccountingSettings.DepartmentAccounts)))
            p.SetValue(model, ((string?)p.GetValue(model) ?? "").Trim());
        var errs = model.Validate();
        if (errs.Count > 0) TempData["Error"] = string.Join(" ", errs.Select(e => I18n.T(e)));
        else { await _store.SaveAsync(AccountingExportService.SettingsKey, model); TempData["Success"] = I18n.T("Đã lưu tài khoản kế toán."); }
        return RedirectToAction(nameof(Index), new { from = from?.ToString("yyyy-MM-dd"), to = to?.ToString("yyyy-MM-dd") });
    }

    /// <summary>Chốt đợt xuất: ghi đợt, đánh dấu chứng từ, trả file</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Export(DateTime from, DateTime to, string format, string? note)
    {
        var (f, t) = Range(from, to);
        var p = await _svc.BuildAsync(f, t);
        if (p.Documents == 0) { TempData["Error"] = I18n.T("Không có chứng từ nào chưa xuất trong kỳ."); return RedirectToAction(nameof(Index), new { from = f.ToString("yyyy-MM-dd"), to = t.ToString("yyyy-MM-dd") }); }
        await using var tx = await _db.Database.BeginTransactionAsync();
        var b = await _svc.CommitAsync(p, f, t, User.GetUserId(), string.IsNullOrWhiteSpace(note) ? null : note.Trim());
        await tx.CommitAsync();
        TempData["Success"] = I18n.T("Đã chốt đợt {0}: {1} chứng từ, {2} dòng bút toán.", b.Number, p.Documents, p.Lines.Count);
        return Download(b, p.Lines, format);
    }

    /// <summary>Tải lại một đợt đã chốt (tái lập từ chứng từ mang mã đợt)</summary>
    public async Task<IActionResult> Batch(int id, string format = "xlsx")
    {
        var b = await _db.AccountingBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (b == null) return NotFound();
        var p = await _svc.BuildAsync(b.FromDate, b.ToDate, id);
        return Download(b, p.Lines, format);
    }

    private FileResult Download(AccountingBatch b, List<JournalLine> lines, string format) =>
        string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase)
            ? File(AccountingRules.Csv(lines), "text/csv; charset=utf-8", $"but-toan-{b.Number}.csv")
            : File(AccountingRules.Xlsx(lines, $"Bút toán {b.Number}"), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"but-toan-{b.Number}.xlsx");
}
