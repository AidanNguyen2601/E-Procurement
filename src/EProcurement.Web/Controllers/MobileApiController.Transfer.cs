using EProcurement.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public record MobileTransferLine(int ItemId, decimal Quantity);
public record MobileTransfer(int FromWarehouseId, int ToWarehouseId, string? Note, List<MobileTransferLine>? Lines);

/// <summary>Chuyển kho trên điện thoại: quét mã hàng ở kho đi, nhập số, lập phiếu chuyển qua chính action của web</summary>
public partial class MobileApiController
{
    /// <summary>Tra mặt hàng đang theo dõi tồn theo mã vạch / mã hàng, kèm tồn của kho đang chọn</summary>
    [HttpGet("stock/item")]
    public async Task<IActionResult> StockItem(string? code, int warehouseId)
    {
        if (!await MayStocktakeAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var k = (code ?? "").Trim();
        var codes = Gs1.LookupCodes(k);
        var item = k.Length == 0 ? null : await _db.Items.AsNoTracking().FirstOrDefaultAsync(i => (codes.Contains(i.Barcode!) || i.Code == k) && _db.ItemStockPolicies.Any(p => p.IsActive && p.ItemId == i.Id));
        if (item == null) return NotFound(new { error = I18n.T("Không tìm thấy mặt hàng đang theo dõi tồn kho có mã này.") });
        return Ok(new { item.Id, item.Code, item.Name, item.Unit, onHand = await WarehouseStock.OnHandAsync(_db, item.Id, warehouseId) });
    }

    [HttpPost("transfers"), Idempotent]
    public async Task<IActionResult> Transfer(MobileTransfer m)
    {
        if (!await MayStocktakeAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var web = Web<WarehousesController>();
        var form = new TransferForm { FromWarehouseId = m.FromWarehouseId, ToWarehouseId = m.ToWarehouseId, Date = DateTime.Today, Note = m.Note,
            Lines = (m.Lines ?? new()).Select(l => new TransferLineInput { ItemId = l.ItemId, Quantity = l.Quantity }).ToList() };
        var result = await web.CreateTransfer(form);
        if (!web.ModelState.IsValid) return Fail(400, string.Join(" ", web.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Distinct()));
        if (result is not RedirectToActionResult r) return Fail(400, "Không lập được phiếu chuyển kho.");
        await web.PublishEventsAsync();
        var id = (int)r.RouteValues!["id"]!;
        return Ok(new { id, number = await _db.StockTransfers.Where(t => t.Id == id).Select(t => t.Number).FirstAsync(), message = web.TempData["Success"] as string });
    }
}
