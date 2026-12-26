using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public record MobileStocktakeOpen(int WarehouseId, string? Note = null, bool IncludeZero = false);
public record MobileCount(List<CountInput>? Counts, bool Submit = false);
public record MobileFoundItem(string? Code, string? LotNo = null, DateTime? LotExpiry = null);

/// <summary>
/// Kiểm kê trên điện thoại: mở đợt, quét mã / nhập số đếm, gửi duyệt. Dùng chính các action của web nên quy tắc giống hệt.
/// Không trả về tồn hệ thống (đếm mù). Giám đốc duyệt trên web.
/// </summary>
public partial class MobileApiController
{
    private async Task<bool> MayStocktakeAsync() => (User.IsAdmin() || User.IsInRole(AppRoles.Buyer)) && !await DeniedAsync("Warehouses");

    [HttpGet("stocktakes")]
    public async Task<IActionResult> Stocktakes()
    {
        if (!await MayStocktakeAsync()) return Ok(new { canCount = false, items = Array.Empty<object>(), warehouses = Array.Empty<object>() });
        var list = await _db.Stocktakes.AsNoTracking().Where(s => s.Status == StocktakeStatus.Counting || s.Status == StocktakeStatus.PendingApproval)
            .OrderByDescending(s => s.Id).Take(PageSize)
            .Select(s => new { s.Id, s.Number, warehouse = s.Warehouse!.Name, s.Date, s.Status, lines = s.Lines.Count, counted = s.Lines.Count(l => l.CountedQty != null) }).ToListAsync();
        var warehouses = await _db.Warehouses.AsNoTracking().Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code).Select(w => new { w.Id, w.Name }).ToListAsync();
        return Ok(new
        {
            canCount = true, warehouses,
            items = list.Select(s => new { s.Id, s.Number, s.warehouse, s.Date, status = s.Status.GetDisplayName(), counting = s.Status == StocktakeStatus.Counting, s.lines, s.counted })
        });
    }

    [HttpGet("stocktakes/{id:int}")]
    public async Task<IActionResult> Stocktake(int id)
    {
        if (!await MayStocktakeAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var s = await _db.Stocktakes.AsNoTracking().Include(x => x.Warehouse).Include(x => x.Lines).ThenInclude(l => l.Item).AsSplitQuery().Where(x => x.Id == id).OrderBy(x => x.Id).FirstOrDefaultAsync();
        if (s == null) return NotFound(new { error = I18n.T("Không tìm thấy đợt kiểm kê.") });
        return Ok(new
        {
            s.Id, s.Number, warehouse = s.Warehouse?.Name, s.Date, status = s.Status.GetDisplayName(), counting = s.Status == StocktakeStatus.Counting,
            lines = s.Lines.OrderBy(l => l.Item!.Code).ThenBy(l => l.LotNo == null && l.LotExpiry == null).ThenBy(l => l.LotExpiry ?? DateTime.MaxValue)
                .Select(l => new { l.Id, itemCode = l.Item!.Code, barcode = l.Item.Barcode, name = l.Item.Name, unit = l.Item.Unit, counted = l.CountedQty, l.Note, lotNo = l.LotNo, lotExpiry = l.LotExpiry })
        });
    }

    [HttpPost("stocktakes")]
    public async Task<IActionResult> OpenStocktake(MobileStocktakeOpen m)
    {
        if (!await MayStocktakeAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var web = Web<StocktakesController>();
        var result = await web.Create(m.WarehouseId, DateTime.Today, m.Note, m.IncludeZero);
        if (web.TempData["Error"] is string error) return Fail(400, error);
        await web.PublishEventsAsync();
        return Ok(new { id = (result as RedirectToActionResult)?.RouteValues?["id"] });
    }

    [HttpPost("stocktakes/{id:int}/count"), Idempotent]
    public async Task<IActionResult> CountStocktake(int id, MobileCount m)
    {
        if (!await MayStocktakeAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var web = Web<StocktakesController>();
        IActionResult result;
        try { result = await web.Count(id, m.Counts ?? new(), m.Submit); }
        catch (DbUpdateConcurrencyException) { return Fail(409, "Đợt kiểm kê vừa được người khác cập nhật – tải lại rồi thử lại."); }
        if (result is NotFoundResult) return NotFound(new { error = I18n.T("Không tìm thấy đợt kiểm kê.") });
        if (web.TempData["Error"] is string error) return Fail(409, error);
        await web.PublishEventsAsync();
        return Ok(new { message = web.TempData["Success"] as string ?? I18n.T("Đã lưu số đếm.") });
    }

    /// <summary>Hàng tìm thấy ngoài danh sách: quét mã vạch / mã hàng để thêm vào đợt đếm</summary>
    [HttpPost("stocktakes/{id:int}/lines"), Idempotent]
    public async Task<IActionResult> AddStocktakeLine(int id, MobileFoundItem m)
    {
        if (!await MayStocktakeAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var code = (m.Code ?? "").Trim();
        var codes = Gs1.LookupCodes(code);
        var item = code.Length == 0 ? null : await _db.Items.AsNoTracking().FirstOrDefaultAsync(i => codes.Contains(i.Barcode!) || i.Code == code);
        if (item == null) return NotFound(new { error = I18n.T("Không tìm thấy mặt hàng có mã này.") });
        var web = Web<StocktakesController>();
        // mã GS1 mang sẵn số lô / hạn dùng: dùng khi ứng dụng không gửi riêng
        var g = Gs1.Parse(code);
        var result = await web.AddLine(id, item.Id, m.LotNo ?? g?.Lot, m.LotExpiry ?? g?.Expiry);
        if (result is NotFoundResult) return NotFound(new { error = I18n.T("Không tìm thấy đợt kiểm kê.") });
        if (result is BadRequestResult) return Fail(409, "Đợt kiểm kê không còn ở bước đếm.");
        if (web.TempData["Error"] is string error) return Fail(400, error);
        return Ok(new { item.Name });
    }
}
