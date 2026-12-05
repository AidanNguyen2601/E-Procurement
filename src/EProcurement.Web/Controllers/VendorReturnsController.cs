using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class ReturnLineInput { public int PurchaseOrderLineId { get; set; } public decimal Quantity { get; set; } public string? Note { get; set; } }

public class ReturnForm
{
    public int PurchaseOrderId { get; set; }
    public int? GoodsReceiptId { get; set; }
    public DateTime ReturnDate { get; set; } = DateTime.Today;
    public ReturnReason Reason { get; set; } = ReturnReason.Defective;
    public string? Note { get; set; }
    public List<ReturnLineInput> Lines { get; set; } = new();
}

/// <summary>
/// Trả hàng cho NCC: lập phiếu (nháp) → gửi trả → NCC xác nhận đã nhận lại. Khi xác nhận, số đã nhận đạt của PO giảm tương ứng
/// để NCC giao bù; nếu hóa đơn đã lập thì bộ phận kế toán đề nghị NCC xuất hóa đơn ghi có.
/// </summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class VendorReturnsController : ProcControllerBase
{
    public VendorReturnsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(ReturnStatus? status)
    {
        var q = Db.VendorReturns.AsNoTracking().Include(r => r.Vendor).Include(r => r.PurchaseOrder).Include(r => r.CreatedBy).Include(r => r.Lines).AsQueryable();
        if (status.HasValue) q = q.Where(r => r.Status == status);
        ViewBag.Status = status;
        ViewBag.Counts = await Db.VendorReturns.GroupBy(r => r.Status).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        ViewData["Title"] = "Trả hàng cho NCC";
        return View(await q.OrderByDescending(r => r.Id).Take(300).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var r = await Db.VendorReturns.AsNoTracking().Include(x => x.Vendor).Include(x => x.PurchaseOrder).Include(x => x.GoodsReceipt).Include(x => x.CreatedBy).Include(x => x.ConfirmedBy)
            .Include(x => x.Lines).ThenInclude(l => l.PurchaseOrderLine).FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        ViewBag.CreditNotes = await Db.VendorCreditNotes.AsNoTracking().Where(c => c.VendorReturnId == id).OrderBy(c => c.Id).ToListAsync();
        ViewBag.History = await HistoryAsync(DocType.VendorReturn, id);
        ViewData["Title"] = "Phiếu trả hàng " + r.Number;
        return View(r);
    }

    private Task<PurchaseOrder?> LoadPoAsync(int id) => Db.PurchaseOrders.Include(p => p.Vendor).Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id);

    private async Task<Dictionary<int, decimal>> PendingAsync(int poId) =>
        await Db.VendorReturnLines.Where(l => l.VendorReturn!.PurchaseOrderId == poId && (l.VendorReturn.Status == ReturnStatus.Draft || l.VendorReturn.Status == ReturnStatus.Sent))
            .GroupBy(l => l.PurchaseOrderLineId).Select(g => new { g.Key, Q = g.Sum(x => x.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Q);

    private static bool Returnable(PurchaseOrder po) => po.Status is PoStatus.Issued or PoStatus.PartiallyReceived or PoStatus.Received;

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Create(int poId, int? grnId, int? inspectionId)
    {
        var po = await LoadPoAsync(poId);
        if (po == null) return NotFound();
        if (!Returnable(po) || po.Lines.All(l => l.ReceivedQuantity <= 0)) { TempData["Error"] = I18n.T("PO chưa có hàng đã nhận để trả."); return RedirectToAction("Details", "PurchaseOrders", new { id = poId }); }
        ViewBag.Po = po; ViewBag.Pending = await PendingAsync(poId);
        ViewBag.Receipts = await Db.GoodsReceipts.AsNoTracking().Where(g => g.PurchaseOrderId == poId).OrderByDescending(g => g.ReceiptDate).ToListAsync();
        ViewData["Title"] = "Lập phiếu trả hàng – " + po.Number;
        var form = new ReturnForm
        {
            PurchaseOrderId = poId, GoodsReceiptId = grnId,
            Lines = po.Lines.OrderBy(l => l.SortOrder).Select(l => new ReturnLineInput { PurchaseOrderLineId = l.Id }).ToList()
        };
        if (inspectionId.HasValue) // điền sẵn từ kết quả kiểm tra chất lượng: số lỗi từng dòng, lý do lỗi
        {
            var qi = await Db.QualityInspections.AsNoTracking().Include(x => x.Lines).ThenInclude(l => l.GoodsReceiptLine).FirstOrDefaultAsync(x => x.Id == inspectionId && x.PurchaseOrderId == poId);
            if (qi != null)
            {
                form.GoodsReceiptId ??= qi.GoodsReceiptId; form.Reason = ReturnReason.Defective; form.Note = "Kết quả kiểm tra chất lượng " + qi.Number;
                var pend = (Dictionary<int, decimal>)ViewBag.Pending;
                foreach (var l in qi.Lines.Where(l => l.QuantityDefect > 0))
                {
                    var fl = form.Lines.FirstOrDefault(x => x.PurchaseOrderLineId == l.GoodsReceiptLine!.PurchaseOrderLineId); var pl = po.Lines.FirstOrDefault(x => x.Id == l.GoodsReceiptLine!.PurchaseOrderLineId);
                    if (fl != null && pl != null) { fl.Quantity = Math.Min(l.QuantityDefect, ReturnRules.Returnable(pl.ReceivedQuantity, pend.GetValueOrDefault(pl.Id))); fl.Note = l.DefectReason; }
                }
            }
        }
        return View(form);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ReturnForm f)
    {
        var po = await LoadPoAsync(f.PurchaseOrderId);
        if (po == null) return NotFound();
        if (!Returnable(po)) return BadRequest();
        var pending = await PendingAsync(po.Id);
        var errors = ReturnRules.Validate(f.Lines.Select(l =>
        {
            var pl = po.Lines.FirstOrDefault(x => x.Id == l.PurchaseOrderLineId);
            return (pl?.Description ?? "?", pl == null ? 0 : l.Quantity, pl == null ? 0 : ReturnRules.Returnable(pl.ReceivedQuantity, pending.GetValueOrDefault(pl.Id)));
        }));
        if (f.ReturnDate.Date > DateTime.Today) errors.Add(I18n.T("Ngày trả không được ở tương lai."));
        if (f.GoodsReceiptId.HasValue && !await Db.GoodsReceipts.AnyAsync(g => g.Id == f.GoodsReceiptId && g.PurchaseOrderId == po.Id)) errors.Add(I18n.T("Phiếu nhận không thuộc PO này."));
        if (f.Reason == ReturnReason.Other && string.IsNullOrWhiteSpace(f.Note)) errors.Add(I18n.T("Lý do khác: ghi rõ trong ghi chú."));
        if (errors.Count > 0) { TempData["Error"] = string.Join(" ", errors); return RedirectToAction(nameof(Create), new { poId = po.Id, grnId = f.GoodsReceiptId }); }

        var r = new VendorReturn
        {
            Number = await DocNumbers.NextAsync(Db.VendorReturns.Select(x => x.Number), "TH"), PurchaseOrderId = po.Id, VendorId = po.VendorId!.Value, GoodsReceiptId = f.GoodsReceiptId,
            ReturnDate = f.ReturnDate.Date, Reason = f.Reason, Note = string.IsNullOrWhiteSpace(f.Note) ? null : f.Note.Trim(), CreatedById = Me
        };
        foreach (var l in f.Lines.Where(l => l.Quantity > 0))
        {
            var pl = po.Lines.First(x => x.Id == l.PurchaseOrderLineId);
            r.Lines.Add(new VendorReturnLine { PurchaseOrderLineId = pl.Id, Quantity = l.Quantity, UnitPrice = pl.UnitPrice, Note = string.IsNullOrWhiteSpace(l.Note) ? null : l.Note.Trim() });
        }
        Db.VendorReturns.Add(r);
        await Db.SaveChangesAsync();
        Log(DocType.VendorReturn, r.Id, "Lập phiếu trả hàng", $"{r.Reason.GetDisplayName()} – giá trị {r.Value.ToMoney()} đ (chưa VAT)");
        Log(DocType.PO, po.Id, $"Lập phiếu trả hàng {r.Number}");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lập {0}.", r.Number);
        return RedirectToAction(nameof(Details), new { id = r.Id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(int id)
    {
        var r = await Db.VendorReturns.FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        if (r.Status != ReturnStatus.Draft) return BadRequest();
        r.Status = ReturnStatus.Sent;
        Log(DocType.VendorReturn, id, "Đã gửi trả hàng cho NCC");
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>NCC xác nhận đã nhận lại hàng trả: giảm số đã nhận đạt của PO</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(int id, string? confirmRef)
    {
        var r = await Db.VendorReturns.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        if (r.Status != ReturnStatus.Sent) return BadRequest();
        if (await ConflictBlockAsync(r.VendorId) is string cb) { TempData["Error"] = cb; return RedirectToAction(nameof(Details), new { id }); }
        if (string.IsNullOrWhiteSpace(confirmRef)) { TempData["Error"] = I18n.T("Nhập chứng từ NCC xác nhận đã nhận lại hàng (biên bản / phiếu nhập lại)."); return RedirectToAction(nameof(Details), new { id }); }
        var po = (await LoadPoAsync(r.PurchaseOrderId))!;
        var before = po.Status;
        ReturnRules.ApplyConfirmed(po, r.Lines);
        r.Status = ReturnStatus.Confirmed; r.ConfirmedAt = DateTime.Now; r.ConfirmedById = Me; r.ConfirmRef = confirmRef.Trim();
        Log(DocType.VendorReturn, id, "NCC xác nhận đã nhận lại hàng", r.ConfirmRef);
        Log(DocType.PO, po.Id, $"Trả hàng {r.Number}: giảm số đã nhận" + (before != po.Status ? " – PO mở lại để giao bù" : ""));
        // Hóa đơn đã lập vượt số đã nhận sau khi trả → cần hóa đơn ghi có
        var invoiced = await Db.InvoiceLines.Where(l => l.Invoice!.PurchaseOrderId == po.Id && l.Invoice.Status != InvoiceStatus.Rejected)
            .GroupBy(l => l.PurchaseOrderLineId).Select(g => new { g.Key, Q = g.Sum(x => x.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Q);
        var over = po.Lines.Where(l => invoiced.GetValueOrDefault(l.Id) > l.ReceivedQuantity).ToList();
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã xác nhận {0}.", r.Number) + (over.Count > 0 ? " " + I18n.T("Hóa đơn đã lập vượt số đã nhận sau khi trả – đề nghị NCC xuất hóa đơn ghi có và ghi nhận ở mục Hóa đơn ghi có.") : "");
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var r = await Db.VendorReturns.FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        if (r.Status is not (ReturnStatus.Draft or ReturnStatus.Sent)) return BadRequest();
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = I18n.T("Nhập lý do hủy."); return RedirectToAction(nameof(Details), new { id }); }
        r.Status = ReturnStatus.Cancelled;
        Log(DocType.VendorReturn, id, "Hủy phiếu trả hàng", reason.Trim());
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }
}
