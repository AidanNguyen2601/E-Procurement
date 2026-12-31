using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public record MobileLine(int? ItemId, string? Description, string? Unit, decimal Quantity, decimal Price);
/// <param name="CheckReason">Lý do vẫn cần mua khi thiết lập bắt buộc lý do và đề nghị có cảnh báo trước khi mua</param>
/// <param name="CustomFields">Trường tùy biến của đề nghị (FieldId → giá trị); null = ứng dụng bản cũ, không đổi giá trị đã có</param>
public record MobileRequest(int Id, string? Title, DateTime NeededDate, PrPriority Priority, string? Purpose, List<MobileLine>? Lines, bool Submit, string? CheckReason = null, Dictionary<int, string?>? CustomFields = null);

/// <summary>Lập / sửa đề nghị mua hàng từ điện thoại (dùng lại action lưu của web)</summary>
public partial class MobileApiController
{
    [HttpGet("items")]
    public async Task<IActionResult> Items(string? q)
    {
        var query = _db.Items.AsNoTracking().Where(i => i.IsActive);
        if (!string.IsNullOrWhiteSpace(q)) { var k = q.Trim(); query = query.Where(i => i.Code.Contains(k) || i.Name.Contains(k) || i.Barcode == k); }
        return Ok(await query.OrderBy(i => i.Code).Take(30).Select(i => new { i.Id, i.Code, i.Name, i.Unit, price = i.ReferencePrice }).ToListAsync());
    }

    /// <summary>Định nghĩa trường tùy biến của đề nghị mua hàng (form lập / sửa trên điện thoại)</summary>
    [HttpGet("custom-fields/purchase-request")]
    public async Task<IActionResult> RequestCustomFields() =>
        Ok((await CustomFieldStore.DefsAsync(_db, CustomFieldTarget.PurchaseRequest)).Select(CustomFieldStore.ForMobile));

    [HttpPost("purchase-requests")]
    public async Task<IActionResult> SaveRequest(MobileRequest m)
    {
        if (await DeniedAsync("PurchaseRequests")) return Forbid(MobileAuthHandler.SchemeName);
        if (m.Id != 0 && !await _db.PurchaseRequests.AnyAsync(p => p.Id == m.Id)) return NotFound(new { error = I18n.T("Không tìm thấy đề nghị.") });
        var vm = new PrFormViewModel
        {
            Id = m.Id, Number = "(tự sinh)", Title = m.Title?.Trim() ?? "", NeededDate = m.NeededDate.Date, Priority = m.Priority, Purpose = m.Purpose,
            Lines = (m.Lines ?? new()).Select(l => new LineInput { ItemId = l.ItemId, Description = l.Description ?? "", Unit = l.Unit, Quantity = l.Quantity, Price = l.Price }).ToList()
        };
        var web = Web<PurchaseRequestsController>();
        web.UseMobileCustomFields(m.CustomFields);
        web.TryValidateModel(vm);
        var result = await web.Save(vm, m.Submit, null, m.CheckReason);
        if (result is ForbidResult) return Fail(409, "Chỉ sửa được đề nghị của bạn ở trạng thái Nháp hoặc Bị từ chối.");
        if (!web.ModelState.IsValid)
            return Fail(400, string.Join(" ", web.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Distinct()));
        await web.PublishEventsAsync();
        var id = (result as RedirectToActionResult)?.RouteValues?["id"] is int saved ? saved : m.Id;
        // vượt ngân sách ở chế độ chặn: đề nghị đã lưu nháp nhưng chưa gửi duyệt
        return Ok(new { id, message = web.TempData["Error"] as string ?? web.TempData["Success"] as string ?? "Đã lưu.", submitted = m.Submit && web.TempData["Error"] == null });
    }
}
