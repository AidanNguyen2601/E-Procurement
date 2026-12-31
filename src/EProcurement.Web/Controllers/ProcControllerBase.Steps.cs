using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;

namespace EProcurement.Web.Controllers;

/// <summary>Tiến độ từng bước (gói thầu, chào giá cạnh tranh) và trường tùy biến trên danh sách – dùng chung cho các controller</summary>
public abstract partial class ProcControllerBase
{
    protected async Task<StepSettings> StepSettingsAsync(StepProcess p) => await HttpContext.RequestServices.GetRequiredService<SettingsStore>().StepsAsync(p);

    protected async Task<StepResult?> StepsOfAsync(StepProcess p, int id) =>
        (await ProcessSteps.ComputeAsync(Db, p, await StepSettingsAsync(p), Settings.TenderComplaintDays,
            p.DocType == DocType.RFQ ? Db.Rfqs.Where(x => x.Id == id).Select(x => x.Id) : Db.Tenders.Where(x => x.Id == id).Select(x => x.Id), DateTime.Now)).FirstOrDefault();

    /// <summary>Trang tổng hợp tiến độ: <paramref name="ids"/> là các chứng từ người dùng được xem (đã lọc từ khóa, hủy / chưa hủy)</summary>
    protected async Task<IActionResult> StepsPageAsync(StepProcess p, IQueryable<int> ids, string? state, string? q, string? step)
    {
        var settings = await StepSettingsAsync(p);
        var all = await ProcessSteps.ComputeAsync(Db, p, settings, Settings.TenderComplaintDays, ids.OrderByDescending(x => x).Take(500), DateTime.Now);
        var list = all.AsEnumerable();
        if (state == "overdue") list = list.Where(r => r.Overdue);
        else if (state == "open") list = list.Where(r => !r.Finished);
        else if (state == "done") list = list.Where(r => r.Finished);
        if (!string.IsNullOrEmpty(step)) list = list.Where(r => r.Current?.Key == step);
        ViewBag.All = all; ViewBag.State = state; ViewBag.Q = q; ViewBag.Step = step; ViewBag.Process = p;
        ViewBag.Defs = settings.Ordered(p).Where(d => d.Enabled).ToList();
        ViewData["Title"] = I18n.T("Tiến độ từng bước") + " – " + I18n.T(p.Title).ToLower();
        return View("~/Views/Shared/ProcessStepsList.cshtml",
            list.OrderByDescending(r => r.Overdue).ThenByDescending(r => r.Current?.DaysLate ?? 0).ThenBy(r => r.Current?.Planned ?? DateTime.MaxValue).ToList());
    }

    /// <summary>Cập nhật một bước của chứng từ rồi quay về thẻ tiến độ trên trang chi tiết</summary>
    protected async Task<IActionResult> SetStepAsync(StepProcess p, int id, DateTime created, bool cancelled, string key, DateTime? plannedDate, bool clearPlanned, DateTime? completedOn, bool undo, string? note)
    {
        var (error, name, changes, n) = await ProcessSteps.UpdateAsync(Db, p, await StepSettingsAsync(p), id, created, cancelled, key, plannedDate, clearPlanned, completedOn, undo, note, Me);
        if (error != null) TempData["Error"] = error;
        else if (changes.Count > 0)
        {
            var action = "Cập nhật bước: " + name;
            Log(p.DocType, id, action[..Math.Min(100, action.Length)], string.Join("; ", changes) + (n != null ? " – " + n : ""));
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã cập nhật bước \"{0}\".", I18n.T(name));
        }
        return RedirectToAction("Details", null, new { id }, "steps");
    }

    // ------------------------------------------------------------------ trường tùy biến trên danh sách
    /// <summary>Lọc danh sách theo trường tùy biến (?cf=Id&amp;cfv=giá trị; số / ngày: cfv "từ", cft "đến"). Đặt ViewBag.Cf cho các partial cột / lọc.</summary>
    protected async Task<IQueryable<T>> CustomFilterAsync<T>(CustomFieldTarget target, IQueryable<T> q, System.Linq.Expressions.Expression<Func<T, int>> id)
    {
        var v = await CustomFieldList.LoadAsync(Db, target, Request.Query["cf"], Request.Query["cfv"], Request.Query["cft"]);
        ViewBag.Cf = v;
        return v.Apply(q, id);
    }

    /// <summary>Nạp giá trị các cột trường tùy biến cho các dòng đang hiện</summary>
    protected async Task CustomValuesAsync(IEnumerable<int> ids)
    {
        if (ViewBag.Cf is CustomFieldList v) await v.LoadValuesAsync(Db, ids);
    }
}
