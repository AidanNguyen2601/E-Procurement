using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Tiến độ từng bước của hồ sơ chào giá cạnh tranh (cấu hình ở Thiết lập → Các bước quy trình)</summary>
public partial class RfqsController
{
    public async Task<IActionResult> Steps(string? state, string? q, string? step)
    {
        IQueryable<Rfq> rq = Db.Rfqs;
        if (!string.IsNullOrWhiteSpace(q)) { var k = q.Trim(); rq = rq.Where(r => r.Number.Contains(k) || r.Title.Contains(k)); }
        rq = state == "cancelled" ? rq.Where(r => r.Status == RfqStatus.Cancelled) : rq.Where(r => r.Status != RfqStatus.Cancelled);
        return await StepsPageAsync(StepProcess.Rfq, rq.Select(r => r.Id), state, q, step);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStep(int id, string key, DateTime? plannedDate, bool clearPlanned, DateTime? completedOn, bool undo, string? note)
    {
        var r = await Db.Rfqs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        return await SetStepAsync(StepProcess.Rfq, id, r.CreatedAt, r.Status == RfqStatus.Cancelled, key, plannedDate, clearPlanned, completedOn, undo, note);
    }
}
