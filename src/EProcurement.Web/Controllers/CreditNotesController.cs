using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class CreditNoteForm
{
    public int PurchaseOrderId { get; set; }
    public int? InvoiceId { get; set; }
    public int? VendorReturnId { get; set; }
    public CreditNoteKind Kind { get; set; } = CreditNoteKind.Return;
    public string? CreditNoteNo { get; set; }
    public DateTime NoteDate { get; set; } = DateTime.Today;
    public decimal SubTotal { get; set; }
    public decimal VatAmount { get; set; }
    public string? Note { get; set; }
}

/// <summary>
/// Hóa đơn điều chỉnh giảm / ghi có của NCC (trả hàng, điều chỉnh giá, chiết khấu). Kế toán ghi nhận → người khác xác nhận →
/// tự động trừ vào đề nghị thanh toán theo hóa đơn kế tiếp của NCC.
/// </summary>
[Authorize(Roles = AppRoles.Finance + "," + AppRoles.Director + "," + AppRoles.Buyer)]
public class CreditNotesController : ProcControllerBase
{
    public CreditNotesController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(CreditNoteStatus? status)
    {
        var q = Db.VendorCreditNotes.AsNoTracking().Include(c => c.Vendor).Include(c => c.PurchaseOrder).AsQueryable();
        if (status.HasValue) q = q.Where(c => c.Status == status);
        ViewBag.Status = status;
        ViewBag.Counts = await Db.VendorCreditNotes.GroupBy(c => c.Status).Select(g => new { g.Key, N = g.Count(), S = g.Sum(x => x.Total) }).ToDictionaryAsync(x => x.Key, x => (x.N, x.S));
        ViewData["Title"] = "Hóa đơn ghi có";
        return View(await q.OrderByDescending(c => c.Id).PageAsync(this));
    }

    public async Task<IActionResult> Details(int id)
    {
        var c = await Db.VendorCreditNotes.AsNoTracking().Include(x => x.Vendor).Include(x => x.PurchaseOrder).Include(x => x.Invoice).Include(x => x.VendorReturn)
            .Include(x => x.AppliedPayment).Include(x => x.CreatedBy).Include(x => x.DecidedBy).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        ViewBag.CanDecide = c.Status == CreditNoteStatus.Received && (User.IsInRole(AppRoles.Accountant) || User.IsAdmin()) && (c.CreatedById != Me || User.IsAdmin());
        ViewBag.Pending = c.Status == CreditNoteStatus.Confirmed ? await Db.Payments.AsNoTracking().Where(p => p.VendorId == c.VendorId && p.Status == PaymentStatus.Requested && p.Type == PaymentType.Invoice && p.NetAmount >= c.Total).OrderBy(p => p.RequestedAt).ToListAsync() : new List<Payment>();
        ViewBag.History = await HistoryAsync(DocType.CreditNote, id);
        ViewData["Title"] = "Hóa đơn ghi có " + c.Number;
        return View(c);
    }

    private async Task<(decimal Ceiling, decimal Credited, string Basis)> CeilingAsync(PurchaseOrder po, int? invoiceId, int? excludeId)
    {
        var prior = Db.VendorCreditNotes.Where(c => c.PurchaseOrderId == po.Id && c.Status != CreditNoteStatus.Rejected && c.Id != (excludeId ?? 0));
        if (invoiceId.HasValue)
        {
            var inv = await Db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == invoiceId && i.PurchaseOrderId == po.Id);
            if (inv != null) return (inv.Total, await prior.Where(c => c.InvoiceId == invoiceId).SumAsync(c => (decimal?)c.Total) ?? 0, "hóa đơn " + inv.InvoiceNo);
        }
        return (po.Total, await prior.SumAsync(c => (decimal?)c.Total) ?? 0, "giá trị PO " + po.Number);
    }

    [Authorize(Roles = AppRoles.Finance)]
    /// <param name="priceGap">Điền sẵn chênh lệch do đơn hàng giảm giá sau khi đã có hóa đơn</param>
    /// <param name="no">Điền sẵn từ tệp XML hóa đơn điều chỉnh giảm (cùng date, sub, vat)</param>
    public async Task<IActionResult> Create(int poId, int? invoiceId, int? returnId, bool priceGap = false, string? no = null, DateTime? date = null, decimal? sub = null, decimal? vat = null)
    {
        var po = await Db.PurchaseOrders.Include(p => p.Vendor).FirstOrDefaultAsync(p => p.Id == poId);
        if (po == null) return NotFound();
        var f = new CreditNoteForm { PurchaseOrderId = poId, InvoiceId = invoiceId, VendorReturnId = returnId };
        if (returnId.HasValue)
        {
            var r = await Db.VendorReturns.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == returnId && x.PurchaseOrderId == poId);
            if (r != null) { f.Kind = CreditNoteKind.Return; f.SubTotal = r.Value; f.VatAmount = Math.Round(r.Value * po.VatPercent / 100m, 0); f.Note = "Trả hàng " + r.Number; }
        }
        if (priceGap && await PriceSettlement.LoadAsync(Db, poId) is { Net: < 0 } gap)
        {
            f.Kind = CreditNoteKind.PriceAdjustment; f.SubTotal = -gap.Net; f.VatAmount = Math.Round(f.SubTotal * po.VatPercent / 100m, 0); f.Note = "Điều chỉnh giảm giá đơn hàng " + po.Number;
            if (gap.InvoiceIds.Count == 1) f.InvoiceId = gap.InvoiceIds[0];
        }
        if (!string.IsNullOrWhiteSpace(no))
        {
            f.Kind = CreditNoteKind.PriceAdjustment; f.CreditNoteNo = no.Trim(); f.NoteDate = date ?? DateTime.Today;
            f.SubTotal = Math.Abs(sub ?? 0); f.VatAmount = Math.Abs(vat ?? 0); f.Note = I18n.T("Hóa đơn điều chỉnh giảm (đọc từ XML)");
        }
        ViewBag.Po = po;
        ViewBag.Invoices = await Db.Invoices.AsNoTracking().Where(i => i.PurchaseOrderId == poId && i.Status != InvoiceStatus.Rejected).OrderBy(i => i.InvoiceDate).ToListAsync();
        ViewData["Title"] = "Ghi nhận hóa đơn ghi có – " + po.Number;
        return View(f);
    }

    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreditNoteForm f)
    {
        var po = await Db.PurchaseOrders.FirstOrDefaultAsync(p => p.Id == f.PurchaseOrderId);
        if (po == null) return NotFound();
        if (!po.VendorId.HasValue) return BadRequest();
        if (string.IsNullOrWhiteSpace(f.CreditNoteNo)) { TempData["Error"] = I18n.T("Nhập số hóa đơn điều chỉnh của NCC."); return RedirectToAction(nameof(Create), new { poId = po.Id, invoiceId = f.InvoiceId, returnId = f.VendorReturnId }); }
        var no = f.CreditNoteNo.Trim();
        if (await Db.VendorCreditNotes.AnyAsync(c => c.VendorId == po.VendorId && c.CreditNoteNo == no && c.Status != CreditNoteStatus.Rejected))
        { TempData["Error"] = I18n.T("Hóa đơn điều chỉnh {0} của NCC này đã được ghi nhận.", no); return RedirectToAction(nameof(Create), new { poId = po.Id, invoiceId = f.InvoiceId, returnId = f.VendorReturnId }); }
        if (f.NoteDate.Date > DateTime.Today) { TempData["Error"] = I18n.T("Ngày hóa đơn không được ở tương lai."); return RedirectToAction(nameof(Create), new { poId = po.Id }); }
        if (f.VendorReturnId.HasValue && !await Db.VendorReturns.AnyAsync(r => r.Id == f.VendorReturnId && r.PurchaseOrderId == po.Id && r.Status == ReturnStatus.Confirmed))
        { TempData["Error"] = I18n.T("Phiếu trả hàng chưa được NCC xác nhận hoặc không thuộc PO này."); return RedirectToAction(nameof(Create), new { poId = po.Id }); }
        var (ceiling, credited, basis) = await CeilingAsync(po, f.InvoiceId, null);
        var err = CreditNoteRules.Validate(f.SubTotal, f.VatAmount, f.SubTotal + f.VatAmount, ceiling, credited);
        if (err != null) { TempData["Error"] = I18n.T(err) + " (" + basis + ")"; return RedirectToAction(nameof(Create), new { poId = po.Id, invoiceId = f.InvoiceId, returnId = f.VendorReturnId }); }
        if (f.Kind == CreditNoteKind.Other && string.IsNullOrWhiteSpace(f.Note)) { TempData["Error"] = I18n.T("Loại khác: ghi rõ lý do."); return RedirectToAction(nameof(Create), new { poId = po.Id }); }

        var c = new VendorCreditNote
        {
            Number = await DocNumbers.NextAsync(Db.VendorCreditNotes.Select(x => x.Number), "GC"), VendorId = po.VendorId!.Value, PurchaseOrderId = po.Id, InvoiceId = f.InvoiceId,
            VendorReturnId = f.VendorReturnId, Kind = f.Kind, CreditNoteNo = no, NoteDate = f.NoteDate.Date, SubTotal = f.SubTotal, VatAmount = f.VatAmount, Total = f.SubTotal + f.VatAmount,
            Note = string.IsNullOrWhiteSpace(f.Note) ? null : f.Note.Trim(), CreatedById = Me
        };
        Db.VendorCreditNotes.Add(c);
        await Db.SaveChangesAsync();
        Log(DocType.CreditNote, c.Id, $"Ghi nhận hóa đơn ghi có {c.CreditNoteNo} – {c.Total.ToMoney()} đ", c.Kind.GetDisplayName());
        Log(DocType.PO, po.Id, $"Ghi nhận hóa đơn ghi có {c.Number}");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã ghi nhận {0} – chờ xác nhận.", c.Number);
        return RedirectToAction(nameof(Details), new { id = c.Id });
    }

    /// <summary>Trừ ghi có đã xác nhận vào một đề nghị thanh toán đang chờ duyệt của cùng NCC (không phải chờ hóa đơn kế tiếp)</summary>
    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ApplyToPayment(int id, int paymentId)
    {
        var c = await Db.VendorCreditNotes.FirstOrDefaultAsync(x => x.Id == id);
        var p = await Db.Payments.FirstOrDefaultAsync(x => x.Id == paymentId);
        if (c == null || p == null) return NotFound();
        if (CreditNoteApply.CanApplyToPending(c, p) is string err) { TempData["Error"] = I18n.T(err); return RedirectToAction(nameof(Details), new { id }); }
        p.CreditDeduction += c.Total; p.NetAmount -= c.Total;
        c.Status = CreditNoteStatus.Applied; c.AppliedPaymentId = p.Id; c.AppliedAmount = c.Total;
        Log(DocType.CreditNote, id, $"Trừ vào đề nghị thanh toán {p.Number} (đang chờ duyệt)");
        Log(DocType.Payment, p.Id, $"Trừ hóa đơn ghi có {c.Number}: −{c.Total.ToMoney()} đ", $"Thực chi còn {p.NetAmount.ToMoney()} đ");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã trừ {0} vào {1}: thực chi còn {2} đ.", c.Number, p.Number, p.NetAmount.ToMoney());
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Kế toán (người khác người ghi nhận) xác nhận hoặc từ chối</summary>
    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide(int id, bool confirm, string? note)
    {
        var c = await Db.VendorCreditNotes.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (c.Status != CreditNoteStatus.Received) return BadRequest();
        if (c.CreatedById == Me && !User.IsAdmin()) return Forbid(); // không tự ghi nhận – tự xác nhận
        if (await ConflictBlockAsync(c.VendorId) is string cb) { TempData["Error"] = cb; return RedirectToAction(nameof(Details), new { id }); }
        if (!confirm && string.IsNullOrWhiteSpace(note)) { TempData["Error"] = I18n.T("Nhập lý do từ chối."); return RedirectToAction(nameof(Details), new { id }); }
        if (confirm)
        {
            var po = (await Db.PurchaseOrders.AsNoTracking().FirstAsync(p => p.Id == c.PurchaseOrderId));
            var (ceiling, credited, _) = await CeilingAsync(po, c.InvoiceId, c.Id);
            if (CreditNoteRules.Validate(c.SubTotal, c.VatAmount, c.Total, ceiling, credited) is string e) { TempData["Error"] = I18n.T(e); return RedirectToAction(nameof(Details), new { id }); }
        }
        c.Status = confirm ? CreditNoteStatus.Confirmed : CreditNoteStatus.Rejected; c.DecidedById = Me; c.DecidedAt = DateTime.Now; c.DecisionNote = note?.Trim();
        Log(DocType.CreditNote, id, confirm ? "Xác nhận hóa đơn ghi có – sẽ trừ vào thanh toán kế tiếp của NCC" : "Từ chối hóa đơn ghi có", note);
        await Db.SaveChangesAsync();
        TempData["Success"] = confirm ? I18n.T("Đã xác nhận {0}. Khoản này tự trừ vào đề nghị thanh toán hóa đơn kế tiếp của NCC.", c.Number) : I18n.T("Đã từ chối {0}.", c.Number);
        return RedirectToAction(nameof(Details), new { id });
    }
}
