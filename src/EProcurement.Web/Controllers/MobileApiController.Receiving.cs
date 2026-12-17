using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public record MobileReceiptLine(int LineId, decimal Accepted, decimal Rejected, string? LotNo, DateTime? ExpiryDate, string? Serials, string? Note);
public record MobileReceipt(DateTime? ReceiptDate, string? DeliveryNoteNo, string? Note, List<MobileReceiptLine>? Lines, int? WarehouseId = null);

/// <summary>Nhận hàng bằng điện thoại: chọn đơn (quét mã QR trên đơn), quét mã vạch từng mặt hàng để cộng số nhận, rồi lập phiếu nhận qua chính action của web</summary>
public partial class MobileApiController
{
    private static readonly PoStatus[] Receivable = { PoStatus.Issued, PoStatus.PartiallyReceived };

    /// <summary>Giống web: chỉ người mua hàng và quản trị lập phiếu nhận, và chức năng chưa bị tắt ở Phân quyền</summary>
    private async Task<bool> MayReceiveAsync() => (User.IsAdmin() || User.IsInRole(AppRoles.Buyer)) && !await DeniedAsync("GoodsReceipts");

    [HttpGet("receiving/orders")]
    public async Task<IActionResult> ReceivingOrders(string? q)
    {
        if (!await MayReceiveAsync()) return Ok(new { canReceive = false, items = Array.Empty<object>() });
        var query = _db.PurchaseOrders.AsNoTracking().Where(p => Receivable.Contains(p.Status));
        if (!string.IsNullOrWhiteSpace(q))
        {
            var k = ReceivingCodes.Parse(q).Value;
            query = query.Where(p => p.Number.Contains(k) || p.Vendor!.Name.Contains(k));
        }
        var list = await query.OrderBy(p => p.DeliveryDate).ThenBy(p => p.Id).Take(PageSize)
            .Select(p => new { p.Id, p.Number, vendor = p.Vendor!.Name, p.DeliveryDate, p.Status, lines = p.Lines.Count, open = p.Lines.Count(l => l.Quantity > l.ReceivedQuantity) }).ToListAsync();
        var today = DateTime.Today;
        return Ok(new
        {
            canReceive = true,
            items = list.Select(p => new { p.Id, p.Number, p.vendor, deliveryDate = p.DeliveryDate, status = p.Status.GetDisplayName(), p.lines, p.open, late = p.DeliveryDate.Date < today })
        });
    }

    [HttpGet("receiving/orders/{id:int}")]
    public async Task<IActionResult> ReceivingOrder(int id)
    {
        if (!await MayReceiveAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var po = await _db.PurchaseOrders.AsNoTracking().Include(p => p.Vendor).Include(p => p.Lines).ThenInclude(l => l.Item).FirstOrDefaultAsync(p => p.Id == id);
        if (po == null) return NotFound(new { error = I18n.T("Không tìm thấy đơn hàng.") });
        if (!Receivable.Contains(po.Status)) return Fail(409, "Chỉ nhận hàng cho PO đã gửi NCC.");
        var whs = await _db.Warehouses.AsNoTracking().Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code).Select(w => new { w.Id, w.Name, w.IsDefault }).ToListAsync();
        return Ok(new
        {
            po.Id, po.Number, vendor = po.Vendor?.Name, deliveryDate = po.DeliveryDate, address = po.DeliveryAddress, warehouses = whs, warehouseId = po.WarehouseId,
            status = po.Status.GetDisplayName(),
            lines = po.Lines.OrderBy(l => l.SortOrder).Select(l => new
            {
                l.Id, itemId = l.ItemId, itemCode = l.Item?.Code, barcode = l.Item?.Barcode, description = l.Description, l.Unit,
                ordered = l.Quantity, received = l.ReceivedQuantity, remaining = l.RemainingQuantity, inspect = l.Item?.InspectOnReceipt ?? false
            }).ToList()
        });
    }

    /// <summary>
    /// Nhận ra chuỗi quét được: mã QR của đơn đặt hàng (hoặc số PO gõ tay) → đơn; mã vạch / mã hàng → mặt hàng kèm các dòng còn phải nhận ở các đơn đang chờ.
    /// <paramref name="orderId"/>: chỉ xét trong đơn đang mở.
    /// </summary>
    [HttpGet("receiving/lookup")]
    public async Task<IActionResult> ReceivingLookup(string? code, int? orderId)
    {
        if (!await MayReceiveAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var (isOrder, value) = ReceivingCodes.Parse(code);
        if (value.Length == 0) return Fail(400, "Chưa có mã để tra.");
        var open = _db.PurchaseOrders.AsNoTracking().Where(p => Receivable.Contains(p.Status));

        if (isOrder || !orderId.HasValue)
        {
            var po = await open.Where(p => p.Number == value).Select(p => new { p.Id, p.Number }).FirstOrDefaultAsync();
            if (po != null) return Ok(new { kind = "order", orderId = po.Id, number = po.Number });
            if (isOrder)
            {
                // đúng mã của hệ thống nhưng đơn không còn nhận được: nói rõ lý do thay vì "không nhận ra"
                var exists = await _db.PurchaseOrders.AnyAsync(p => p.Number == value);
                return exists ? Fail(409, "Đơn này không còn ở trạng thái chờ nhận hàng.") : Fail(404, "Không nhận ra mã này.");
            }
        }

        var codes = Gs1.LookupCodes(value);
        var item = await _db.Items.AsNoTracking().Where(i => codes.Contains(i.Barcode!) || i.Code == value).Select(i => new { i.Id, i.Code, i.Name, i.Unit }).FirstOrDefaultAsync();
        if (item == null) return Fail(404, "Không nhận ra mã này.");
        var lines = open.Where(p => !orderId.HasValue || p.Id == orderId)
            .SelectMany(p => p.Lines.Where(l => l.ItemId == item.Id && l.Quantity > l.ReceivedQuantity).Select(l => new { orderId = p.Id, orderNumber = p.Number, lineId = l.Id, remaining = l.Quantity - l.ReceivedQuantity }))
            .OrderBy(x => x.orderNumber).ThenBy(x => x.lineId);
        return Ok(new { kind = "item", item.Id, item.Code, item.Name, item.Unit, lines = await lines.Take(20).ToListAsync() });
    }

    [HttpPost("receiving/orders/{id:int}"), Idempotent]
    public async Task<IActionResult> Receive(int id, MobileReceipt m)
    {
        if (!await MayReceiveAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var po = await _db.PurchaseOrders.AsNoTracking().Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id);
        if (po == null) return NotFound(new { error = I18n.T("Không tìm thấy đơn hàng.") });
        var vm = new ReceiptFormViewModel
        {
            PurchaseOrderId = id, ReceiptDate = (m.ReceiptDate ?? DateTime.Today).Date, DeliveryNoteNo = m.DeliveryNoteNo?.Trim(), Note = m.Note?.Trim(), WarehouseId = m.WarehouseId,
            // chỉ nhận các dòng thật sự thuộc đơn này; dòng lạ bị bỏ qua thay vì lập nhầm
            Lines = (m.Lines ?? new()).Where(l => po.Lines.Any(x => x.Id == l.LineId)).Select(l => new ReceiptLineInput
            {
                PurchaseOrderLineId = l.LineId, QuantityAccepted = l.Accepted, QuantityRejected = l.Rejected, LotNo = l.LotNo?.Trim(),
                ExpiryDate = l.ExpiryDate, SerialNumbers = l.Serials, Note = l.Note?.Trim()
            }).ToList()
        };
        var web = Web<GoodsReceiptsController>();
        web.TryValidateModel(vm);
        IActionResult result;
        try { result = await web.Create(vm); }
        catch (DbUpdateConcurrencyException) { return Fail(409, "Đơn hàng vừa được người khác cập nhật – tải lại rồi thử lại."); }
        if (result is NotFoundResult) return NotFound(new { error = I18n.T("Không tìm thấy đơn hàng.") });
        if (result is BadRequestResult) return Fail(409, "Chỉ nhận hàng cho PO đã gửi NCC.");
        if (!web.ModelState.IsValid)
            return Fail(400, string.Join(" ", web.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Distinct()));
        if (web.TempData["Error"] is string error) return Fail(403, error);
        await web.PublishEventsAsync();
        var grn = await _db.GoodsReceipts.AsNoTracking().Where(g => g.PurchaseOrderId == id && g.ReceivedById == Me).OrderByDescending(g => g.Id).Select(g => g.Number).FirstOrDefaultAsync();
        var status = await _db.PurchaseOrders.AsNoTracking().Where(p => p.Id == id).Select(p => p.Status).FirstAsync();
        return Ok(new
        {
            number = grn, status = status.GetDisplayName(), complete = status == PoStatus.Received,
            message = web.TempData["Success"] as string ?? "Đã lưu.", info = web.TempData["Info"] as string
        });
    }

    /// <summary>Thêm ảnh hàng nhận vào phiếu vừa lập (mỗi lần một ảnh JPEG / PNG, tối đa 8 ảnh)</summary>
    [HttpPost("receiving/receipts/{number}/photos")]
    [RequestSizeLimit(ReceiptPhotos.MaxBytes + 1024 * 1024)]
    public async Task<IActionResult> ReceiptPhoto(string number, IFormFile? file)
    {
        if (!await MayReceiveAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var grn = await _db.GoodsReceipts.AsNoTracking().Where(g => g.Number == number).Select(g => new { g.Id, g.Number, g.PurchaseOrderId, g.ReceivedById, g.CreatedAt }).FirstOrDefaultAsync();
        if (grn == null) return NotFound(new { error = I18n.T("Không tìm thấy phiếu nhận.") });
        var note = ReceiptPhotos.NoteFor(grn.Number);
        var existing = await _db.Attachments.CountAsync(a => a.DocumentType == DocType.PO && a.DocumentId == grn.PurchaseOrderId && a.Note == note);
        if (ReceiptPhotos.Problem(grn.CreatedAt, DateTime.Now, existing, grn.ReceivedById == Me || User.IsAdmin()) is string problem) return Fail(403, problem);
        if (file == null || file.Length == 0) return Fail(400, "Chưa có ảnh.");
        if (file.Length > ReceiptPhotos.MaxBytes) return Fail(400, "Ảnh quá lớn (tối đa 8 MB).");
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var bytes = ms.ToArray();
        if (ReceiptPhotos.Detect(bytes) is not { } kind) return Fail(400, "Chỉ nhận ảnh JPEG hoặc PNG.");
        _db.Attachments.Add(new Attachment
        {
            DocumentType = DocType.PO, DocumentId = grn.PurchaseOrderId, FileName = $"{grn.Number}-anh-{existing + 1}{kind.Extension}", ContentType = kind.ContentType,
            Size = bytes.Length, Data = bytes, Note = note, UploadedById = Me, UploadedAt = DateTime.Now
        });
        await _db.SaveChangesAsync();
        return Ok(new { count = existing + 1 });
    }
}
