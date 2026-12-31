using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Tiến độ từng bước của gói thầu (cấu hình ở Thiết lập → Các bước quy trình)</summary>
public partial class TendersController
{
    /// <summary>Tiến độ từng bước của mọi gói thầu người dùng được xem</summary>
    public async Task<IActionResult> Steps(string? state, string? q, string? step)
    {
        IQueryable<Tender> tq = Db.Tenders;
        if (!User.IsPurchasing() && !IsDirector) tq = tq.Where(t => t.Committee.Any(m => m.UserId == Me) || t.Appraisals.Any(a => !a.IsVoid && a.AppraiserId == Me));
        if (!string.IsNullOrWhiteSpace(q)) { var k = q.Trim(); tq = tq.Where(t => t.Number.Contains(k) || t.Title.Contains(k)); }
        tq = state == "cancelled" ? tq.Where(t => t.Status == TenderStatus.Cancelled) : tq.Where(t => t.Status != TenderStatus.Cancelled);
        return await StepsPageAsync(StepProcess.Tender, tq.Select(t => t.Id), state, q, step);
    }

    /// <summary>Đặt lại hạn của một bước cho gói thầu này / đánh dấu hoàn thành bước bổ sung / ghi chú</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStep(int id, string key, DateTime? plannedDate, bool clearPlanned, DateTime? completedOn, bool undo, string? note)
    {
        var t = await Db.Tenders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        return await SetStepAsync(StepProcess.Tender, id, t.CreatedAt, t.Status == TenderStatus.Cancelled, key, plannedDate, clearPlanned, completedOn, undo, note);
    }
}
