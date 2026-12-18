using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public class XmlImportModel
{
    public PurchaseOrder Po { get; set; } = null!;
    public EInvoiceData Data { get; set; } = null!;
    public int[] Map { get; set; } = Array.Empty<int>();
    public List<string> Errors { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public EInvSignResult? Signature { get; set; }
    public string XmlBase64 { get; set; } = "";
    public string FileName { get; set; } = "invoice.xml";
}

/// <summary>Nhập hóa đơn điện tử từ file XML: đọc, kiểm tra (MST người bán, tiền, trùng), xem trước ghép dòng với PO rồi tạo hóa đơn qua luồng đối chiếu 3 bên sẵn có</summary>
public partial class InvoicesController
{
    private const int MaxXmlBytes = 2 * 1024 * 1024;

    private async Task<XmlImportModel> AnalyzeAsync(PurchaseOrder po, byte[] bytes, string fileName, int[]? map = null)
    {
        var m = new XmlImportModel { Po = po, XmlBase64 = Convert.ToBase64String(bytes), FileName = fileName };
        using var ms = new MemoryStream(bytes);
        m.Data = EInvoiceXml.Parse(ms);
        var d = m.Data;
        m.Map = map != null && map.Length == d.Lines.Count ? map : EInvoiceMatcher.Match(d.Lines, po.Lines.ToList());
        if (string.IsNullOrWhiteSpace(d.No)) m.Errors.Add(I18n.T("Thiếu số hóa đơn (SHDon)."));
        if (d.Date == null) m.Errors.Add(I18n.T("Thiếu ngày lập hóa đơn (NLap)."));
        if (d.Lines.Count == 0) m.Errors.Add(I18n.T("Hóa đơn không có dòng hàng hóa / dịch vụ."));
        if (!string.IsNullOrEmpty(d.Currency) && !d.Currency.Equals("VND", StringComparison.OrdinalIgnoreCase)) m.Errors.Add(I18n.T("Hóa đơn bằng {0} – chỉ nhập được hóa đơn VND.", d.Currency));
        var vendorTax = po.Vendor?.TaxCode;
        if (string.IsNullOrWhiteSpace(d.SellerTax)) m.Errors.Add(I18n.T("Thiếu mã số thuế người bán."));
        else if (!TaxCode.Same(d.SellerTax, vendorTax)) m.Errors.Add(I18n.T("MST người bán {0} khác MST của nhà cung cấp trong PO ({1}) – có thể không đúng hóa đơn của NCC này.", d.SellerTax, vendorTax ?? "—"));
        else if (!TaxCode.ChecksumOk(d.SellerTax)) m.Warnings.Add(I18n.T("MST người bán {0} không đúng quy tắc kiểm tra chữ số – kiểm tra lại với cơ quan thuế.", d.SellerTax));
        m.Signature = EInvoiceSignature.Verify(bytes, d.SellerTax, await HttpContext.RequestServices.GetRequiredService<CaSignatureService>().TrustedAsync(DateTime.Now), DateTime.Now, Settings.CheckCertificateRevocation);
        if (m.Signature.Status == EInvSignStatus.Invalid) m.Errors.Add(I18n.T("Chữ ký số không hợp lệ: {0} Yêu cầu nhà cung cấp gửi lại tệp gốc.", string.Join(" ", m.Signature.Notes)));
        else if (m.Signature.Status == EInvSignStatus.Missing) m.Warnings.Add(I18n.T("Tệp không có chữ ký số của người bán – hóa đơn điện tử hợp lệ phải có. Tra cứu hóa đơn trên cổng của cơ quan thuế trước khi thanh toán."));
        else if (m.Signature.Status == EInvSignStatus.Unsupported) m.Warnings.Add(I18n.T("Có chữ ký số nhưng hệ thống không kiểm được: {0} Tra cứu hóa đơn trên cổng của cơ quan thuế.", string.Join(" ", m.Signature.Notes)));
        else foreach (var n in m.Signature.Notes) m.Warnings.Add(n);
        if (d.HasDiscountLines) m.Warnings.Add(I18n.T("Hóa đơn có dòng chiết khấu – số tiền sau chiết khấu có thể lệch đơn giá; kiểm tra kết quả đối chiếu."));
        if (Math.Abs(d.SubTotal + d.Vat - d.Total) > 2) m.Warnings.Add(I18n.T("Tiền hàng {0} + thuế {1} ≠ tổng thanh toán {2}.", d.SubTotal.ToMoney(), d.Vat.ToMoney(), d.Total.ToMoney()));
        var sumLines = d.Lines.Sum(l => l.Amount);
        if (d.Lines.Count > 0 && Math.Abs(sumLines - d.SubTotal) > Math.Max(2, d.Lines.Count)) m.Warnings.Add(I18n.T("Tổng các dòng {0} ≠ tiền hàng {1}.", sumLines.ToMoney(), d.SubTotal.ToMoney()));
        var series = (d.Series ?? "").Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(d.No) && await Db.Invoices.AnyAsync(i => i.VendorId == po.VendorId && i.InvoiceNo == d.No.Trim() && i.Series == (series == "" ? null : series) && i.Status != InvoiceStatus.Rejected))
            m.Errors.Add(I18n.T("Hóa đơn {0} {1} của NCC đã được ghi nhận – không nhận trùng.", series, d.No));
        for (var i = 0; i < d.Lines.Count; i++) if (m.Map[i] == 0) m.Warnings.Add(I18n.T("Dòng {0} \"{1}\" chưa ghép được với dòng PO – chọn dòng PO tương ứng hoặc bỏ qua.", i + 1, d.Lines[i].Name));
        var dup = m.Map.Where(x => x != 0).GroupBy(x => x).FirstOrDefault(g => g.Count() > 1);
        if (dup != null) m.Errors.Add(I18n.T("Hai dòng hóa đơn cùng ghép vào một dòng PO."));
        return m;
    }

    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(MaxXmlBytes + 4096)]
    public async Task<IActionResult> ImportXml(int poId, IFormFile? file)
    {
        var po = await LoadPoAsync(poId);
        if (po == null) return NotFound();
        IActionResult Back(string err) { TempData["Error"] = err; return RedirectToAction(nameof(Create), new { poId }); }
        if (file == null || file.Length == 0) return Back(I18n.T("Chọn file XML hóa đơn điện tử."));
        if (file.Length > MaxXmlBytes) return Back(I18n.T("File XML quá lớn (tối đa 2 MB)."));
        if (!Path.GetExtension(file.FileName).Equals(".xml", StringComparison.OrdinalIgnoreCase)) return Back(I18n.T("Chỉ nhận file .xml."));
        byte[] bytes; using (var ms = new MemoryStream()) { await file.CopyToAsync(ms); bytes = ms.ToArray(); }
        try { var model = await AnalyzeAsync(po, bytes, Path.GetFileName(file.FileName)); ViewData["Title"] = I18n.T("Nhập hóa đơn từ XML – {0}", po.Number); return View("ImportXml", model); }
        catch (FormatException ex) { return Back(ex.Message); }
    }

    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmXml(int poId, string? xml, string? fileName, List<int>? map)
    {
        var po = await LoadPoAsync(poId);
        if (po == null) return NotFound();
        byte[] bytes; try { bytes = Convert.FromBase64String(xml ?? ""); } catch (FormatException) { return BadRequest(); }
        if (bytes.Length == 0 || bytes.Length > MaxXmlBytes) return BadRequest();
        XmlImportModel model;
        try { model = await AnalyzeAsync(po, bytes, fileName ?? "invoice.xml", map?.ToArray()); }
        catch (FormatException ex) { TempData["Error"] = ex.Message; return RedirectToAction(nameof(Create), new { poId }); }
        var poIds = po.Lines.Select(l => l.Id).ToHashSet();
        if (model.Map.Any(x => x != 0 && !poIds.Contains(x))) return BadRequest();
        if (model.Errors.Count > 0) { ViewData["Title"] = I18n.T("Nhập hóa đơn từ XML – {0}", po.Number); return View("ImportXml", model); }
        var d = model.Data;
        var f = new InvoiceForm { PurchaseOrderId = po.Id, InvoiceNo = d.No.Trim(), Series = d.Series, InvoiceDate = d.Date!.Value, VatAmount = d.Vat };
        for (var i = 0; i < d.Lines.Count; i++)
            if (model.Map[i] != 0) f.Lines.Add(new InvoiceLineInput { PurchaseOrderLineId = model.Map[i], Quantity = d.Lines[i].Quantity, UnitPrice = d.Lines[i].UnitPrice });
        using var ms = new MemoryStream(bytes);
        var formFile = new FormFile(ms, 0, bytes.Length, "file", model.FileName) { Headers = new HeaderDictionary(), ContentType = "application/xml" };
        var (inv, match, err) = await InvoiceFactory.CreateAsync(Db, _fin, po, f, formFile, Settings.MaxAttachmentMb * 1024 * 1024, Me, null, Settings.CheckCertificateRevocation, amountsFromXml: true);
        if (err != null) { TempData["Error"] = err; return RedirectToAction(nameof(Create), new { poId }); }
        await Db.SaveChangesAsync();
        Log(DocType.Invoice, inv!.Id, $"Nhận hóa đơn điện tử XML {inv.Series} {inv.InvoiceNo} – {inv.Total.ToMoney()} đ");
        Log(DocType.Invoice, inv.Id, "Kiểm tra chữ ký số người bán: " + model.Signature!.Status switch
        {
            EInvSignStatus.Trusted => "hợp lệ", EInvSignStatus.Unconfirmed => "nội dung nguyên vẹn, chưa xác nhận đủ chứng thư", EInvSignStatus.Missing => "tệp không có chữ ký", _ => "không kiểm được"
        }, VendorMailText.Cut(string.Join(" ", new[] { model.Signature.Signer == null ? null : "Người ký: " + model.Signature.Signer + "." }.Concat(model.Signature.Notes).Where(x => x != null)), 500));
        Log(DocType.Invoice, inv.Id, match!.Ok ? "Đối chiếu 3 bên: khớp" : "Đối chiếu 3 bên: lệch", inv.MatchNote);
        Log(DocType.PO, po.Id, $"Nhận hóa đơn {inv.Number} ({inv.InvoiceNo}) từ XML");
        await Db.SaveChangesAsync();
        TempData[match.Ok ? "Success" : "Error"] = match.Ok ? I18n.T("Đã nhận {0} từ XML – khớp 3 bên.", inv.Number) : I18n.T("Đã nhận {0} từ XML – LỆCH: {1}", inv.Number, inv.MatchNote);
        return RedirectToAction(nameof(Details), new { id = inv.Id });
    }
}
