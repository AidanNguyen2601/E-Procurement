using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Dùng lại đề nghị: sao chép đề nghị cũ và đề nghị định kỳ</summary>
public partial class PurchaseRequestsController
{
    /// <summary>Đổ nội dung đề nghị cũ vào form tạo mới (chưa lưu gì); null nếu không được phép chép</summary>
    private async Task<PrFormViewModel?> CopyFormAsync(int sourceId)
    {
        var src = await Db.PurchaseRequests.AsNoTracking().Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == sourceId);
        if (src == null || !CanViewPr(src) || !PrTemplates.CanReuse(src)) return null;
        var lines = await PrTemplates.LinesAsync(Db, src);
        ViewBag.CopiedFrom = src.Number;
        ViewBag.CopyNotes = lines.Where(l => l.Note != null).Select(l => l.Note!).ToList();
        return new PrFormViewModel
        {
            Number = "(tự sinh khi lưu)", Title = src.Title, Priority = PrPriority.Normal, Purpose = src.Purpose,
            Lines = lines.Select(l => new LineInput { ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, Price = l.Price }).ToList()
        };
    }

    private IQueryable<PrSchedule> MySchedules => User.IsAdmin() ? Db.PrSchedules : Db.PrSchedules.Where(s => s.OwnerId == Me);

    public async Task<IActionResult> Schedules() =>
        View(await MySchedules.AsNoTracking().Include(s => s.SourceRequest).Include(s => s.Owner).Include(s => s.LastRequest)
            .OrderByDescending(s => s.IsActive).ThenBy(s => s.NextRunDate).ToListAsync());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSchedule(int prId, PrFrequency frequency, DateTime? startDate, DateTime? endDate, int leadDays = 14)
    {
        var src = await Db.PurchaseRequests.AsNoTracking().FirstOrDefaultAsync(p => p.Id == prId);
        if (src == null) return NotFound();
        if (!CanViewPr(src)) return Forbid();
        IActionResult Back(string e) { TempData["Error"] = e; return RedirectToAction(nameof(Details), new { id = prId }); }
        if (!PrTemplates.CanReuse(src)) return Back(I18n.T("Đề nghị theo hợp đồng khung phải đặt từ catalog hợp đồng, không sao chép hoặc lặp định kỳ."));
        if (!Enum.IsDefined(frequency) || startDate is not DateTime start || start.Date <= DateTime.Today) return Back(I18n.T("Chọn chu kỳ và ngày bắt đầu từ ngày mai trở đi."));
        if (endDate.HasValue && endDate.Value.Date < start.Date) return Back(I18n.T("Ngày kết thúc phải sau ngày bắt đầu."));
        if (leadDays is < 0 or > 365) return Back(I18n.T("Số ngày cần hàng từ 0 đến 365."));
        if (await Db.PrSchedules.AnyAsync(s => s.SourceRequestId == prId && s.OwnerId == Me && s.IsActive)) return Back(I18n.T("Bạn đã đặt lịch định kỳ cho đề nghị này."));
        Db.PrSchedules.Add(new PrSchedule { CompanyId = src.CompanyId, SourceRequestId = prId, OwnerId = Me, Frequency = frequency, StartDate = start.Date, NextRunDate = start.Date, EndDate = endDate?.Date, LeadDays = leadDays });
        Log(DocType.PR, prId, "Đặt lịch định kỳ", $"{frequency.GetDisplayName()}, từ {start:dd/MM/yyyy}");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã đặt lịch. Đến ngày {0:dd/MM/yyyy} hệ thống tạo đề nghị nháp và báo cho bạn.", start);
        return RedirectToAction(nameof(Schedules));
    }

    /// <summary>Tạm dừng / chạy lại. Chạy lại thì bỏ qua các kỳ đã lỡ.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleSchedule(int id)
    {
        var s = await MySchedules.FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        if (!s.IsActive)
        {
            var next = s.NextRunDate > DateTime.Today ? s.NextRunDate : PrTemplates.NextRun(s.StartDate, s.Frequency, DateTime.Today);
            if (s.EndDate < next) { TempData["Error"] = I18n.T("Lịch đã qua ngày kết thúc – xóa và đặt lịch mới."); return RedirectToAction(nameof(Schedules)); }
            s.NextRunDate = next; s.LastError = null;
        }
        s.IsActive = !s.IsActive;
        await Db.SaveChangesAsync();
        TempData["Success"] = s.IsActive ? I18n.T("Đã chạy lại lịch, kỳ tới {0:dd/MM/yyyy}.", s.NextRunDate) : I18n.T("Đã tạm dừng lịch.");
        return RedirectToAction(nameof(Schedules));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSchedule(int id)
    {
        var s = await MySchedules.FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        Db.PrSchedules.Remove(s);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã xóa lịch. Các đề nghị đã tạo vẫn giữ nguyên.");
        return RedirectToAction(nameof(Schedules));
    }

    /// <summary>Tạo ngay một đề nghị nháp, không làm đổi kỳ kế tiếp</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RunSchedule(int id)
    {
        if (!await MySchedules.AnyAsync(x => x.Id == id)) return NotFound();
        var pr = await HttpContext.RequestServices.GetRequiredService<PrScheduleService>().RunAsync(id, DateTime.Today, manual: true);
        if (pr == null) { TempData["Error"] = I18n.T("Người phụ trách đã bị khóa tài khoản – lịch tự dừng."); return RedirectToAction(nameof(Schedules)); }
        TempData["Success"] = I18n.T("Đã tạo {0} (nháp). Kiểm tra và gửi duyệt.", pr.Number);
        return RedirectToAction(nameof(Details), new { id = pr.Id });
    }
}
