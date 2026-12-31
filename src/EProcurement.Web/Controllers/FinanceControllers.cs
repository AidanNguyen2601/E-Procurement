using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class InvoiceLineInput { public int PurchaseOrderLineId { get; set; } public decimal Quantity { get; set; } public decimal UnitPrice { get; set; } }

public class InvoiceForm
{
    public int PurchaseOrderId { get; set; }
    public string InvoiceNo { get; set; } = "";
    public string? Series { get; set; }
    public DateTime InvoiceDate { get; set; } = DateTime.Today;
    /// <summary>Thuế GTGT ghi trên hóa đơn (để trống = tính theo % VAT của PO)</summary>
    public decimal? VatAmount { get; set; }
    public List<InvoiceLineInput> Lines { get; set; } = new();
    /// <summary>Hóa đơn điều chỉnh tăng sau khi đơn đổi giá: chỉ có số tiền, không có số lượng</summary>
    public bool PriceAdjustment { get; set; }
    public decimal? AdjustAmount { get; set; }
}

/// <summary>Tạo hóa đơn + đối chiếu 3 bên – dùng chung cho kế toán nhập và NCC gửi qua cổng</summary>
public static class InvoiceFactory
{
    public static async Task<(Invoice? Invoice, MatchResult? Match, string? Error)> CreateAsync(EProcDbContext db, FinanceService fin, PurchaseOrder po, InvoiceForm f,
        IFormFile? file, int maxBytes, int? userId, int? vendorUserId, bool checkRevocation = false, bool amountsFromXml = false)
    {
        // tệp XML: kiểm chữ ký số, đối chiếu (hoặc điền) số liệu trước khi xét các ô đã nhập
        byte[]? fileBytes = null; InvoiceXmlCheck.Outcome? xml = null;
        if (file != null && file.Length > 0 && file.Length <= maxBytes)
        {
            using (var ms0 = new MemoryStream()) { await file.CopyToAsync(ms0); fileBytes = ms0.ToArray(); }
            if (Path.GetExtension(file.FileName).Equals(".xml", StringComparison.OrdinalIgnoreCase))
            {
                var vendorTax = await db.Vendors.Where(v => v.Id == po.VendorId).Select(v => v.TaxCode).FirstOrDefaultAsync();
                xml = InvoiceXmlCheck.Check(fileBytes, f, po, vendorTax, await CaSignatureService.TrustedAsync(db, DateTime.Now), DateTime.Now, checkRevocation, amountsFromXml);
                if (xml.Error != null) return (null, null, xml.Error);
            }
        }
        // hóa đơn thay thế / điều chỉnh: phải tìm được hóa đơn gốc trên cùng đơn hàng
        Invoice? replaced = null;
        if (xml?.Data is { RelatedKind: int rk } rd)
        {
            var orig = await InvoiceXmlCheck.FindOriginalAsync(db, po.VendorId!.Value, rd);
            if (rk == 2 && orig == null) return (null, null, I18n.T("Không tìm thấy hóa đơn gốc {0} {1} của nhà cung cấp – ghi nhận hóa đơn gốc trước.", rd.RelatedSeries, rd.RelatedNo));
            if (orig != null && orig.PurchaseOrderId != po.Id) return (null, null, I18n.T("Hóa đơn gốc {0} {1} thuộc đơn hàng khác.", orig.Series, orig.InvoiceNo));
            if (rk == 1 && orig != null)
            {
                if (orig.Status is InvoiceStatus.PaymentRequested or InvoiceStatus.Paid)
                    return (null, null, I18n.T("Hóa đơn gốc {0} {1} đã đề nghị thanh toán – không tự thay thế được; hủy đề nghị thanh toán hoặc xử lý tay.", orig.Series, orig.InvoiceNo));
                replaced = orig;
            }
        }
        f.InvoiceNo = (f.InvoiceNo ?? "").Trim(); f.Series = string.IsNullOrWhiteSpace(f.Series) ? null : f.Series.Trim().ToUpperInvariant();
        if (f.InvoiceNo.Length == 0 || f.InvoiceNo.Length > 30) return (null, null, "Nhập số hóa đơn (tối đa 30 ký tự).");
        if (f.InvoiceDate.Date > DateTime.Today) return (null, null, "Ngày hóa đơn không được ở tương lai.");
        if (await db.Invoices.AnyAsync(i => i.VendorId == po.VendorId && i.InvoiceNo == f.InvoiceNo && i.Series == f.Series && i.Status != InvoiceStatus.Rejected))
            return (null, null, $"Hóa đơn {f.Series} {f.InvoiceNo} của NCC đã được ghi nhận – không nhận trùng.");
        var lines = f.PriceAdjustment ? new List<InvoiceLineInput>() : f.Lines.Where(l => l.Quantity > 0).ToList();
        var adjust = new List<(int LineId, decimal Amount)>();
        if (f.PriceAdjustment)
        {
            var gap = await PriceSettlement.LoadAsync(db, po.Id);
            if (gap.Net <= 0) return (null, null, "Đơn hàng không có chênh lệch tăng giá cần xuất hóa đơn điều chỉnh.");
            if (f.AdjustAmount is not > 0) return (null, null, "Nhập tiền hàng điều chỉnh tăng lớn hơn 0.");
            adjust = PriceSettlement.Allocate(gap, Math.Round(f.AdjustAmount.Value, 0));
            if (adjust.Count == 0) adjust.Add((po.Lines.OrderBy(l => l.SortOrder).First().Id, Math.Round(f.AdjustAmount.Value, 0))); // giá đã về như cũ sau khi từng ghi có
        }
        else if (lines.Count == 0) return (null, null, "Nhập số lượng cho ít nhất một dòng.");
        if (lines.Any(l => l.UnitPrice < 0 || po.Lines.All(p => p.Id != l.PurchaseOrderLineId))) return (null, null, "Dòng hóa đơn không hợp lệ.");
        if (file != null && file.Length > 0)
        {
            if (file.Length > maxBytes) return (null, null, "File hóa đơn quá lớn.");
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext is not (".pdf" or ".xml" or ".jpg" or ".jpeg" or ".png" or ".zip")) return (null, null, "File hóa đơn: pdf, xml, jpg, png hoặc zip.");
        }
        var inv = new Invoice
        {
            Number = await DocNumbers.NextAsync(db.Invoices.Select(i => i.Number), "HDV"), VendorId = po.VendorId!.Value, PurchaseOrderId = po.Id,
            InvoiceNo = f.InvoiceNo, Series = f.Series, InvoiceDate = f.InvoiceDate.Date, DueDate = FinanceService.DueDate(f.InvoiceDate, po.PaymentTerms),
            FromPortal = vendorUserId.HasValue, IsPriceAdjustment = f.PriceAdjustment, CreatedById = userId, VendorUserId = vendorUserId, CreatedAt = DateTime.Now
        };
        foreach (var l in lines)
            inv.Lines.Add(new InvoiceLine { PurchaseOrderLineId = l.PurchaseOrderLineId, Quantity = l.Quantity, UnitPrice = Math.Round(l.UnitPrice, 0), Amount = Math.Round(l.Quantity * l.UnitPrice, 0) });
        foreach (var (line, amount) in adjust) inv.Lines.Add(new InvoiceLine { PurchaseOrderLineId = line, Quantity = 0, UnitPrice = 0, Amount = amount });
        inv.SubTotal = inv.Lines.Sum(l => l.Amount);
        inv.VatAmount = f.VatAmount.HasValue ? Math.Round(f.VatAmount.Value, 0) : Math.Round(inv.SubTotal * po.VatPercent / 100m, 0);
        inv.Total = inv.SubTotal + inv.VatAmount;
        if (xml?.Signature is { } sig)
        {
            inv.SignatureStatus = sig.Status.ToString();
            inv.SignatureNote = VendorMailText.Cut(string.Join(" ", new[] { sig.Signer == null ? null : "Người ký: " + sig.Signer + (sig.Issuer == null ? "" : " (" + sig.Issuer + ")") + "." }.Concat(sig.Notes).Where(x => x != null)), 500);
        }
        if (fileBytes != null)
        {
            inv.Attachment = new InvoiceFile { FileData = fileBytes }; inv.FileName = Path.GetFileName(file!.FileName); inv.ContentType = file.ContentType ?? "application/octet-stream";
        }
        var match = await fin.MatchAsync(inv, po, replaced?.Id);
        inv.Status = match.Ok ? InvoiceStatus.Matched : InvoiceStatus.Exception;
        var note = (replaced == null ? "" : I18n.T("Thay thế hóa đơn {0} {1} ({2}).", replaced.Series, replaced.InvoiceNo, replaced.Number) + " ") + match.Summary;
        inv.MatchNote = note.Length > 2000 ? note[..2000] : note;
        if (replaced != null)
        {
            replaced.Status = InvoiceStatus.Rejected;
            replaced.DecisionNote = VendorMailText.Cut(I18n.T("Bị thay thế bởi hóa đơn {0} {1} ({2}).", inv.Series, inv.InvoiceNo, inv.Number), 1000);
        }
        db.Invoices.Add(inv);
        return (inv, match, null);
    }
}

/// <summary>Hóa đơn NCC: tiếp nhận, đối chiếu 3 bên, xử lý sai lệch, đề nghị thanh toán</summary>
[Authorize(Roles = AppRoles.Finance + "," + AppRoles.Director + "," + AppRoles.Buyer)]
public partial class InvoicesController : ProcControllerBase
{
    private readonly FinanceService _fin;
    public InvoicesController(EProcDbContext db, IOptions<ProcurementSettings> s, FinanceService fin) : base(db, s) => _fin = fin;

    public async Task<IActionResult> Index(InvoiceStatus? status, bool overdue = false, int? year = null, DateTime? from = null, DateTime? to = null, int? vendorId = null, string? keyword = null)
    {
        var range = DateFilter.Resolve(year, from, to);
        var q = Db.Invoices.AsNoTracking().Include(i => i.Vendor).Include(i => i.PurchaseOrder).Between(i => i.InvoiceDate, range);
        if (vendorId.HasValue) q = q.Where(i => i.VendorId == vendorId);
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(i => i.Number.Contains(keyword) || i.InvoiceNo.Contains(keyword) || i.PurchaseOrder!.Number.Contains(keyword));
        ViewBag.Range = range; ViewBag.VendorId = vendorId; ViewBag.Keyword = keyword;
        ViewBag.Vendors = await Db.Vendors.AsNoTracking().OrderBy(v => v.Name).Select(v => new KeyValuePair<int, string>(v.Id, v.Name)).ToListAsync();
        if (status.HasValue) q = q.Where(i => i.Status == status);
        if (overdue) q = q.Where(i => i.Status != InvoiceStatus.Paid && i.Status != InvoiceStatus.Rejected && i.DueDate < DateTime.Today);
        ViewBag.Status = status; ViewBag.Overdue = overdue;
        ViewBag.Counts = await Db.Invoices.GroupBy(i => i.Status).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        // PO đã nhận hàng còn phần chưa có hóa đơn: hai truy vấn cộng gộp theo PO (mỗi bảng quét một lần) rồi ghép; chỉ lấy 200 PO cũ nhất
        var receivedRows = await Db.PurchaseOrderLines.Where(l => l.PurchaseOrder!.Status == PoStatus.Received || l.PurchaseOrder.Status == PoStatus.PartiallyReceived)
            .GroupBy(l => l.PurchaseOrderId).Select(g => new { PoId = g.Key, Received = g.Sum(l => l.ReceivedQuantity * l.UnitPrice), OrderDate = g.Max(l => l.PurchaseOrder!.OrderDate) }).ToListAsync();
        var invoicedMap = await Db.InvoiceLines.Where(x => x.Invoice!.Status != InvoiceStatus.Rejected)
            .GroupBy(x => x.Invoice!.PurchaseOrderId).Select(g => new { PoId = g.Key, Invoiced = g.Sum(x => x.Amount) }).ToDictionaryAsync(x => x.PoId, x => x.Invoiced);
        var remainingRows = receivedRows.Select(r => new { Id = r.PoId, r.OrderDate, Remaining = r.Received - invoicedMap.GetValueOrDefault(r.PoId) })
            .Where(x => x.Remaining > 1000).OrderBy(x => x.OrderDate).Take(200).ToList();
        var remainingIds = remainingRows.Select(x => x.Id).ToList();
        var uninvPos = await Db.PurchaseOrders.AsNoTracking().Include(p => p.Vendor).Where(p => remainingIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        ViewBag.Uninvoiced = remainingRows.Where(x => uninvPos.ContainsKey(x.Id)).Select(x => (uninvPos[x.Id], Remaining: x.Remaining)).ToList();
        ViewData["Title"] = "Hóa đơn nhà cung cấp";
        return View(await q.OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id).PageAsync(this));
    }

    private Task<PurchaseOrder?> LoadPoAsync(int id) =>
        Db.PurchaseOrders.Include(p => p.Vendor).Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id);

    [Authorize(Roles = AppRoles.Finance)]
    public async Task<IActionResult> Create(int poId)
    {
        var po = await LoadPoAsync(poId);
        if (po == null) return NotFound();
        var invoiced = await Db.InvoiceLines.Where(l => l.Invoice!.PurchaseOrderId == poId && l.Invoice.Status != InvoiceStatus.Rejected)
            .GroupBy(l => l.PurchaseOrderLineId).Select(g => new { g.Key, Q = g.Sum(x => x.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Q);
        ViewBag.Po = po; ViewBag.Invoiced = invoiced;
        ViewBag.ReaderEnabled = HttpContext.RequestServices.GetRequiredService<IInvoiceDocumentReader>().Enabled;
        ViewData["Title"] = "Nhận hóa đơn – " + po.Number;
        return View(new InvoiceForm
        {
            PurchaseOrderId = poId,
            Lines = po.Lines.OrderBy(l => l.SortOrder).Select(l => new InvoiceLineInput
                { PurchaseOrderLineId = l.Id, Quantity = Math.Max(0, l.ReceivedQuantity - invoiced.GetValueOrDefault(l.Id)), UnitPrice = l.UnitPrice }).ToList()
        });
    }

    /// <summary>Ghi nhận hóa đơn điều chỉnh tăng sau khi đơn đổi giá</summary>
    [Authorize(Roles = AppRoles.Finance)]
    public async Task<IActionResult> Adjustment(int poId)
    {
        var po = await LoadPoAsync(poId);
        if (po == null) return NotFound();
        var gap = await PriceSettlement.LoadAsync(Db, poId);
        if (gap.Net <= 0) { TempData["Error"] = I18n.T("Đơn hàng không có chênh lệch tăng giá cần xuất hóa đơn điều chỉnh."); return RedirectToAction("Details", "PurchaseOrders", new { id = poId }); }
        ViewBag.Po = po; ViewBag.Gap = gap;
        ViewData["Title"] = "Hóa đơn điều chỉnh tăng – " + po.Number;
        return View(new InvoiceForm { PurchaseOrderId = poId, PriceAdjustment = true, AdjustAmount = gap.Net });
    }

    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(30 * 1024 * 1024)]
    public async Task<IActionResult> Create(InvoiceForm f, IFormFile? file, string? docData, string? docName)
    {
        var po = await LoadPoAsync(f.PurchaseOrderId);
        if (po == null) return NotFound();
        // tệp đã đọc tự động ở bước trước (giữ trong trang dưới dạng base64) khi người dùng không chọn tệp khác
        if ((file == null || file.Length == 0) && !string.IsNullOrEmpty(docData))
        {
            byte[] bytes; try { bytes = Convert.FromBase64String(docData); } catch (FormatException) { return BadRequest(); }
            var name = Path.GetFileName(docName ?? "invoice.pdf");
            file = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", name) { Headers = new HeaderDictionary(), ContentType = InvoiceDocs.ContentType(name) };
        }
        var (inv, match, err) = await InvoiceFactory.CreateAsync(Db, _fin, po, f, file, Settings.MaxAttachmentMb * 1024 * 1024, Me, null, Settings.CheckCertificateRevocation);
        if (err != null) { TempData["Error"] = I18n.T(err); return RedirectToAction(f.PriceAdjustment ? nameof(Adjustment) : nameof(Create), new { poId = po.Id }); }
        await Db.SaveChangesAsync();
        Log(DocType.Invoice, inv!.Id, $"Nhận hóa đơn {inv.Series} {inv.InvoiceNo} – {inv.Total.ToMoney()} đ");
        Log(DocType.Invoice, inv.Id, match!.Ok ? "Đối chiếu 3 bên: khớp" : "Đối chiếu 3 bên: lệch", inv.MatchNote);
        Log(DocType.PO, po.Id, $"Nhận hóa đơn {inv.Number} ({inv.InvoiceNo})");
        await Db.SaveChangesAsync();
        TempData[match.Ok ? "Success" : "Error"] = match.Ok ? I18n.T("Đã nhận {0} – khớp 3 bên.", inv.Number) : I18n.T("Đã nhận {0} – LỆCH: {1}", inv.Number, inv.MatchNote);
        return RedirectToAction(nameof(Details), new { id = inv.Id });
    }

    /// <summary>Đọc hóa đơn PDF / ảnh bằng dịch vụ AI rồi mở lại trang nhập với số liệu điền sẵn – người dùng kiểm tra trước khi lưu</summary>
    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(ClaudeInvoiceReader.MaxBytes + 8192)]
    public async Task<IActionResult> ReadDocument(int poId, IFormFile? file)
    {
        var po = await LoadPoAsync(poId);
        if (po == null) return NotFound();
        IActionResult Back(string err) { TempData["Error"] = err; return RedirectToAction(nameof(Create), new { poId }); }
        var reader = HttpContext.RequestServices.GetRequiredService<IInvoiceDocumentReader>();
        if (!reader.Enabled) return Back(I18n.T("Chưa bật đọc hóa đơn tự động."));
        if (file == null || file.Length == 0) return Back(I18n.T("Chọn tệp hóa đơn PDF hoặc ảnh."));
        if (file.Length > Math.Min(ClaudeInvoiceReader.MaxBytes, Settings.MaxAttachmentMb * 1024 * 1024)) return Back(I18n.T("Tệp quá lớn."));
        if (!InvoiceDocs.Readable(file.FileName)) return Back(I18n.T("Chỉ đọc được tệp PDF, JPG hoặc PNG."));
        byte[] bytes; using (var ms = new MemoryStream()) { await file.CopyToAsync(ms); bytes = ms.ToArray(); }
        var read = await reader.ReadAsync(bytes, file.FileName, HttpContext.RequestAborted);
        if (read.Error != null) return Back(read.Error);
        var d = read.Data!;
        var invoiced = await Db.InvoiceLines.Where(l => l.Invoice!.PurchaseOrderId == poId && l.Invoice.Status != InvoiceStatus.Rejected)
            .GroupBy(l => l.PurchaseOrderLineId).Select(g => new { g.Key, Q = g.Sum(x => x.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Q);
        var (form, notes) = InvoiceDocs.Prefill(d, po);
        Log(DocType.PO, po.Id, "Đọc tự động hóa đơn " + Path.GetFileName(file.FileName), d.Series + " " + d.No);
        await Db.SaveChangesAsync();
        ViewBag.Po = po; ViewBag.Invoiced = invoiced; ViewBag.ReadNotes = notes;
        ViewBag.DocData = Convert.ToBase64String(bytes); ViewBag.DocName = Path.GetFileName(file.FileName);
        ViewData["Title"] = "Nhận hóa đơn – " + po.Number;
        return View(nameof(Create), form);
    }

    public async Task<IActionResult> Details(int id)
    {
        var inv = await Db.Invoices.AsNoTracking().Include(i => i.Vendor).Include(i => i.CreatedBy).Include(i => i.Lines).ThenInclude(l => l.PurchaseOrderLine)
            .FirstOrDefaultAsync(i => i.Id == id);
        if (inv == null) return NotFound();
        var po = await LoadPoAsync(inv.PurchaseOrderId);
        ViewBag.Po = po;
        ViewBag.Match = await _fin.MatchAsync(inv, po!);
        ViewBag.Payments = await Db.Payments.AsNoTracking().Include(p => p.ApprovedBy).Where(p => p.InvoiceId == id).OrderBy(p => p.RequestedAt).ToListAsync();
        ViewBag.Proposal = inv.Status == InvoiceStatus.Matched ? await _fin.ProposeAsync(inv, po!) : null;
        ViewBag.History = await HistoryAsync(DocType.Invoice, id);
        ViewData["Title"] = $"Hóa đơn {inv.Number}";
        return View(inv);
    }

    public async Task<IActionResult> File(int id)
    {
        var inv = await Db.Invoices.AsNoTracking().Include(i => i.Attachment).FirstOrDefaultAsync(i => i.Id == id);
        return inv?.Attachment?.FileData == null ? NotFound() : File(inv.Attachment.FileData, inv.ContentType ?? "application/octet-stream", inv.FileName ?? "hoa-don");
    }

    /// <summary>Đối chiếu lại (sau khi nhận thêm hàng)</summary>
    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Rematch(int id)
    {
        var inv = await Db.Invoices.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id);
        if (inv == null) return NotFound();
        if (inv.Status is not (InvoiceStatus.Received or InvoiceStatus.Exception or InvoiceStatus.Matched)) return BadRequest();
        var m = await _fin.MatchAsync(inv, (await LoadPoAsync(inv.PurchaseOrderId))!);
        inv.Status = m.Ok ? InvoiceStatus.Matched : InvoiceStatus.Exception; inv.MatchNote = m.Summary.Length > 2000 ? m.Summary[..2000] : m.Summary;
        Log(DocType.Invoice, id, m.Ok ? "Đối chiếu lại: khớp" : "Đối chiếu lại: vẫn lệch", inv.MatchNote);
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Giám đốc chấp nhận hóa đơn lệch (có lý do) hoặc kế toán / Giám đốc từ chối</summary>
    [HttpPost, ValidateAntiForgeryToken]
    [RequireSignature(DocType.Invoice)]
    public async Task<IActionResult> Decide(int id, bool accept, string? reason)
    {
        var inv = await Db.Invoices.FindAsync(id);
        if (inv != null && await ConflictBlockAsync(inv.VendorId) is string cbInv) { TempData["Error"] = cbInv; return RedirectToAction(nameof(Details), new { id }); }
        if (inv == null) return NotFound();
        if (accept && !(User.IsAdmin() || User.IsInRole(AppRoles.Director))) return Forbid();
        if (!accept && !(User.IsInRole(AppRoles.Accountant) || User.IsAdmin() || User.IsInRole(AppRoles.Director))) return Forbid();
        if (inv.Status is not (InvoiceStatus.Exception or InvoiceStatus.Matched or InvoiceStatus.Received)) return BadRequest();
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = I18n.T("Nhập lý do."); return RedirectToAction(nameof(Details), new { id }); }
        if (accept && inv.Status != InvoiceStatus.Exception) return BadRequest();
        inv.Status = accept ? InvoiceStatus.Matched : InvoiceStatus.Rejected;
        inv.DecisionNote = reason.Trim();
        Log(DocType.Invoice, id, accept ? "Giám đốc chấp nhận hóa đơn lệch" : "Từ chối hóa đơn", reason.Trim());
        await Db.SaveChangesAsync();
        TempData["Success"] = accept ? I18n.T("Đã chấp nhận hóa đơn – có thể đề nghị thanh toán.") : I18n.T("Đã từ chối hóa đơn.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestPayment(int id, string? note, bool takeDiscount = false)
    {
        var inv = await Db.Invoices.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id);
        if (inv == null) return NotFound();
        if (inv.Status != InvoiceStatus.Matched) { TempData["Error"] = I18n.T("Chỉ đề nghị thanh toán hóa đơn đã khớp (hoặc đã được chấp nhận)."); return RedirectToAction(nameof(Details), new { id }); }
        var po = (await LoadPoAsync(inv.PurchaseOrderId))!;
        var p = await _fin.ProposeAsync(inv, po);
        var pay = new Payment
        {
            Number = await DocNumbers.NextAsync(Db.Payments.Select(x => x.Number), "TT"), Type = PaymentType.Invoice, VendorId = inv.VendorId, InvoiceId = inv.Id,
            ContractId = po.ContractId, Amount = p.Amount, PenaltyAmount = p.Penalty, AdvanceDeduction = p.AdvanceDeduction, RetentionAmount = p.Retention, CreditDeduction = p.CreditDeduction, NetAmount = p.Net,
            Note = string.Join(" · ", new[] { $"Thanh toán hóa đơn {inv.Series} {inv.InvoiceNo} – {po.Number}", p.Note, note?.Trim() }.Where(s => !string.IsNullOrEmpty(s))),
            RequestedById = Me, RequestedAt = DateTime.Now
        };
        if (takeDiscount)
        {
            var vendor = await Db.Vendors.AsNoTracking().FirstAsync(v => v.Id == inv.VendorId);
            var term = CashFlowRules.EffectiveTerm(inv.EarlyDiscountPercent, inv.EarlyDiscountDays, vendor.EarlyDiscountPercent, vendor.EarlyDiscountDays);
            var (ed, edErr) = EarlyDiscountRules.Compute(term, inv.InvoiceDate, pay.Amount, pay.NetAmount, DateTime.Today);
            if (ed == null) { TempData["Error"] = I18n.T(edErr!); return RedirectToAction(nameof(Details), new { id }); }
            pay.EarlyDiscountAmount = ed.Amount; pay.EarlyDiscountDeadline = ed.Deadline; pay.NetAmount -= ed.Amount;
            pay.Note = (pay.Note + $" · Chiết khấu thanh toán sớm {ed.Percent:0.##}%: −{ed.Amount.ToMoney()} đ (chi trước {ed.Deadline:dd/MM/yyyy})").Trim();
        }
        if (pay.Note!.Length > 1000) pay.Note = pay.Note[..1000];
        Db.Payments.Add(pay);
        inv.Status = InvoiceStatus.PaymentRequested;
        await Db.SaveChangesAsync();
        if (p.CreditNoteIds is { Count: > 0 })
        {
            foreach (var cn in await Db.VendorCreditNotes.Where(c => p.CreditNoteIds.Contains(c.Id) && c.Status == CreditNoteStatus.Confirmed).ToListAsync())
            { cn.Status = CreditNoteStatus.Applied; cn.AppliedPaymentId = pay.Id; cn.AppliedAmount = cn.Total; Log(DocType.CreditNote, cn.Id, $"Trừ vào đề nghị thanh toán {pay.Number}"); }
            await Db.SaveChangesAsync();
        }
        Log(DocType.Payment, pay.Id, $"Đề nghị thanh toán {pay.NetAmount.ToMoney()} đ", pay.Note);
        await StartPaymentFlowAsync(pay);
        Log(DocType.Invoice, inv.Id, $"Lập đề nghị thanh toán {pay.Number}");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lập {0}: thực chi {1} đ – chờ Giám đốc duyệt.", pay.Number, pay.NetAmount.ToMoney());
        return RedirectToAction("Details", "Payments", new { id = pay.Id });
    }
}

/// <summary>Đề nghị thanh toán: Giám đốc duyệt (hoặc theo luồng duyệt cấu hình), kế toán ghi nhận đã chi</summary>
[Authorize]
public partial class PaymentsController : ProcControllerBase
{
    public PaymentsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    private const string Viewers = AppRoles.Finance + "," + AppRoles.Director + "," + AppRoles.Buyer;
    private bool IsViewer => User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Accountant) || User.IsInRole(AppRoles.Director) || User.IsInRole(AppRoles.Buyer);
    private ApprovalFlowService Flows => HttpContext?.RequestServices?.GetService<ApprovalFlowService>() ?? new ApprovalFlowService(Db);

    [Authorize(Roles = Viewers)]
    public async Task<IActionResult> Index(PaymentStatus? status, int? year = null, DateTime? from = null, DateTime? to = null, int? vendorId = null, PaymentType? type = null, string? keyword = null)
    {
        var range = DateFilter.Resolve(year, from, to);
        var q = Db.Payments.AsNoTracking().Include(p => p.Vendor).Include(p => p.Invoice).Include(p => p.Contract).Between(p => p.RequestedAt, range);
        if (vendorId.HasValue) q = q.Where(p => p.VendorId == vendorId);
        if (type.HasValue) q = q.Where(p => p.Type == type);
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(p => p.Number.Contains(keyword) || (p.PaymentRef != null && p.PaymentRef.Contains(keyword)) || (p.Note != null && p.Note.Contains(keyword)));
        ViewBag.Range = range; ViewBag.VendorId = vendorId; ViewBag.Type = type; ViewBag.Keyword = keyword;
        ViewBag.Vendors = await Db.Vendors.AsNoTracking().OrderBy(v => v.Name).Select(v => new KeyValuePair<int, string>(v.Id, v.Name)).ToListAsync();
        if (status.HasValue) q = q.Where(p => p.Status == status);
        ViewBag.Status = status;
        ViewBag.Counts = await Db.Payments.GroupBy(p => p.Status).Select(g => new { g.Key, N = g.Count(), S = g.Sum(x => x.NetAmount) }).ToDictionaryAsync(x => x.Key, x => (x.N, x.S));
        ViewData["Title"] = "Thanh toán";
        return View(await q.OrderByDescending(p => p.RequestedAt).ThenByDescending(p => p.Id).PageAsync(this));
    }

    public async Task<IActionResult> Details(int id)
    {
        var p = await Db.Payments.AsNoTracking().Include(x => x.Vendor).Include(x => x.Invoice).Include(x => x.Contract).Include(x => x.Milestone)
            .Include(x => x.RequestedBy).Include(x => x.ApprovedBy).Include(x => x.PaidBy).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        // người duyệt theo luồng (vd. trưởng bộ phận) xem được đề nghị mình duyệt dù không có quyền xem danh sách thanh toán
        if (!IsViewer && !await ApprovalFlowService.IsApproverOfAsync(Db, User, DocType.Payment, id)) return Forbid();
        ViewBag.History = await HistoryAsync(DocType.Payment, id);
        ViewBag.FlowRunning = await Flows.IsRunningAsync(DocType.Payment, id);
        ViewBag.CanDecide = p.Status == PaymentStatus.Requested && (ViewBag.FlowRunning ? await Flows.CanDecideAsync(User, DocType.Payment, id) : User.IsAdmin() || User.IsInRole(AppRoles.Director));
        if (p.Status == PaymentStatus.Requested && p.Vendor != null) ViewBag.WithholdingPreview = await HttpContext.RequestServices.GetRequiredService<WithholdingService>().PreviewAsync(p.Vendor, p.Amount);
        ViewData["Title"] = $"Đề nghị thanh toán {p.Number}";
        return View(p);
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequireSignature(DocType.Payment)]
    public async Task<IActionResult> Decide(int id, bool approve, string? comment)
    {
        var p = await Db.Payments.Include(x => x.Invoice).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        if (p.Status != PaymentStatus.Requested) return BadRequest();
        // luồng duyệt cấu hình đang chạy: người duyệt của bước hiện tại; không có luồng: Giám đốc / Quản trị
        var flowRunning = await Flows.IsRunningAsync(DocType.Payment, id);
        if (flowRunning ? !await Flows.CanDecideAsync(User, DocType.Payment, id) : !(User.IsAdmin() || User.IsInRole(AppRoles.Director))) return Forbid();
        if (p.RequestedById == Me && !User.IsAdmin()) return Forbid(); // không tự đề nghị – tự duyệt
        if (await ConflictBlockAsync(p.VendorId) is string cb) { TempData["Error"] = cb; return RedirectToAction(nameof(Details), new { id }); }
        if (approve)
        {
            // Phân tách nhiệm vụ: người nhận hàng của đơn không duyệt thanh toán đơn đó; không tự đề nghị – tự duyệt
            var receivers = p.Invoice == null ? new List<int?>() : await Db.GoodsReceipts.Where(g => g.PurchaseOrderId == p.Invoice.PurchaseOrderId).Select(g => (int?)g.ReceivedById).ToListAsync();
            var sodErr = await SodGuardAsync(Sod.ReceivePay, receivers, I18n.T("người nhận hàng của đơn không được duyệt thanh toán đơn đó"))
                ?? await SodGuardAsync(Sod.PayRequestApprove, new int?[] { p.RequestedById }, I18n.T("không tự đề nghị – tự duyệt thanh toán"));
            if (sodErr != null) { TempData["Error"] = sodErr; return RedirectToAction(nameof(Details), new { id }); }
        }
        if (!approve && string.IsNullOrWhiteSpace(comment)) { TempData["Error"] = I18n.T("Nhập lý do từ chối."); return RedirectToAction(nameof(Details), new { id }); }
        string? flowAction = null;
        if (flowRunning)
        {
            var d = await Flows.DecideAsync(User, DocType.Payment, id, approve, comment);
            if (d.Error != null) { TempData["Error"] = d.Error; return RedirectToAction(nameof(Details), new { id }); }
            flowAction = d.Action; comment = d.Comment;
            if (d.Outcome == FlowOutcome.Pending)
            {
                Log(DocType.Payment, id, d.Action, comment);
                await Db.SaveChangesAsync();
                TempData["Success"] = I18n.T("Đã duyệt bước của bạn – {0} chuyển bước duyệt tiếp theo.", p.Number);
                return RedirectToAction(nameof(Details), new { id });
            }
        }
        if (approve)
        {
            p.Status = PaymentStatus.Approved; p.ApprovedById = Me; p.ApprovedAt = DateTime.Now;
            var vendor = await Db.Vendors.AsNoTracking().FirstAsync(v => v.Id == p.VendorId);
            await HttpContext.RequestServices.GetRequiredService<WithholdingService>().ApplyAsync(p, vendor);
            if (p.WithholdingTotal > 0) Log(DocType.Payment, id, $"Khấu trừ thuế {p.WithholdingTotal.ToMoney()} đ", p.WithholdingNote);
        }
        else
        {
            p.Status = PaymentStatus.Rejected; p.RejectReason = comment!.Trim(); if (p.Invoice != null) p.Invoice.Status = InvoiceStatus.Matched;
            foreach (var cn in await Db.VendorCreditNotes.Where(c => c.AppliedPaymentId == p.Id).ToListAsync()) // trả lại các ghi có đã trừ để trừ vào lần thanh toán sau
            { cn.Status = CreditNoteStatus.Confirmed; cn.AppliedPaymentId = null; cn.AppliedAmount = 0; Log(DocType.CreditNote, cn.Id, $"Hoàn lại – đề nghị thanh toán {p.Number} bị từ chối"); }
        }
        Log(DocType.Payment, id, flowAction ?? (approve ? "Giám đốc duyệt thanh toán" : "Giám đốc từ chối thanh toán"), comment);
        await Db.SaveChangesAsync();
        TempData["Success"] = approve ? I18n.T("Đã duyệt {0} – chuyển kế toán chi.", p.Number) : I18n.T("Đã từ chối {0}.", p.Number);
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkPaid(int id, DateTime paidAt, string? paymentRef)
    {
        var p = await Db.Payments.Include(x => x.Invoice).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        if (p.Status != PaymentStatus.Approved) { TempData["Error"] = I18n.T("Chỉ ghi nhận chi cho đề nghị đã được duyệt."); return RedirectToAction(nameof(Details), new { id }); }
        if (await SodGuardAsync(Sod.PayApproveRelease, new int?[] { p.ApprovedById }, I18n.T("người duyệt thanh toán không được trực tiếp ghi nhận chi")) is string sod) { TempData["Error"] = sod; return RedirectToAction(nameof(Details), new { id }); }
        if (BankHoldBlock(await Db.Vendors.AsNoTracking().FirstOrDefaultAsync(v => v.Id == p.VendorId)) is string hold) { TempData["Error"] = hold; return RedirectToAction(nameof(Details), new { id }); }
        if (string.IsNullOrWhiteSpace(paymentRef)) { TempData["Error"] = I18n.T("Nhập số chứng từ chi / ủy nhiệm chi."); return RedirectToAction(nameof(Details), new { id }); }
        if (paidAt.Date > DateTime.Today) { TempData["Error"] = I18n.T("Ngày chi không được ở tương lai."); return RedirectToAction(nameof(Details), new { id }); }
        if (EarlyDiscountRules.CheckPaidDate(p.EarlyDiscountAmount, p.EarlyDiscountDeadline, paidAt) is string late) { TempData["Error"] = I18n.T(late); return RedirectToAction(nameof(Details), new { id }); }
        p.Status = PaymentStatus.Paid; p.PaidAt = paidAt.Date; p.PaidById = Me; p.PaymentRef = paymentRef.Trim();
        if (p.Invoice != null) p.Invoice.Status = InvoiceStatus.Paid;
        Log(DocType.Payment, id, $"Đã chi {p.NetAmount.ToMoney()} đ", $"UNC {p.PaymentRef} ngày {p.PaidAt:dd/MM/yyyy}");
        if (p.InvoiceId.HasValue) Log(DocType.Invoice, p.InvoiceId.Value, $"Đã thanh toán theo {p.Number}");
        if (p.ContractId.HasValue) Log(DocType.Contract, p.ContractId.Value, $"Thanh toán {p.Type.GetDisplayName().ToLower()} {p.Number}: {p.NetAmount.ToMoney()} đ");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã ghi nhận chi {0}.", p.Number);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Bỏ chiết khấu thanh toán sớm (không kịp chi trước hạn hưởng): thực chi trở về đủ số; nếu đã duyệt thì phải trình duyệt lại vì số tiền chi tăng</summary>
    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ForfeitDiscount(int id)
    {
        var p = await Db.Payments.FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        if (p.EarlyDiscountAmount <= 0 || p.Status is not (PaymentStatus.Requested or PaymentStatus.Approved)) { TempData["Error"] = I18n.T("Đề nghị này không có chiết khấu có thể bỏ."); return RedirectToAction(nameof(Details), new { id }); }
        var d = p.EarlyDiscountAmount; var wasApproved = p.Status == PaymentStatus.Approved;
        p.NetAmount += d; p.EarlyDiscountAmount = 0; p.EarlyDiscountDeadline = null;
        if (wasApproved) { p.Status = PaymentStatus.Requested; p.ApprovedById = null; p.ApprovedAt = null; await StartPaymentFlowAsync(p); }
        Log(DocType.Payment, id, $"Bỏ chiết khấu thanh toán sớm {d.ToMoney()} đ", wasApproved ? $"Thực chi tăng lên {p.NetAmount.ToMoney()} đ – trình Giám đốc duyệt lại" : $"Thực chi {p.NetAmount.ToMoney()} đ");
        await Db.SaveChangesAsync();
        TempData["Success"] = wasApproved ? I18n.T("Đã bỏ chiết khấu; đề nghị quay lại chờ duyệt vì số chi tăng.") : I18n.T("Đã bỏ chiết khấu thanh toán sớm.");
        return RedirectToAction(nameof(Details), new { id });
    }
}
