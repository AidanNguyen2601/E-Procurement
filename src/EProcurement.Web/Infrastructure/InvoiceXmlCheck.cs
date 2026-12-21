using System.Security.Cryptography.X509Certificates;
using EProcurement.Web.Controllers;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>
/// Kiểm tệp XML đính kèm khi lập hóa đơn (kế toán nhập tay, nhập từ XML, NCC gửi qua cổng): đọc dữ liệu, kiểm chữ ký số người bán,
/// đối chiếu với số liệu đã nhập; để trống số hóa đơn thì điền từ XML. Thuần (không đọc CSDL) để kiểm thử.
/// </summary>
public static class InvoiceXmlCheck
{
    public record Outcome(EInvoiceData? Data, EInvSignResult? Signature, string? Error);

    /// <param name="amountsFromXml">Dòng / thuế đã lấy từ chính tệp (nhập từ XML): không so tiền lần nữa (có thể bỏ dòng không thuộc PO)</param>
    public static Outcome Check(byte[] xml, InvoiceForm f, PurchaseOrder po, string? vendorTax, IEnumerable<X509Certificate2> trusted, DateTime now, bool checkRevocation, bool amountsFromXml)
    {
        EInvoiceData d;
        try { d = EInvoiceXml.Parse(new MemoryStream(xml)); }
        catch (FormatException ex) { return new(null, null, I18n.T("Tệp XML không đọc được là hóa đơn điện tử: {0}", ex.Message)); }
        var sign = EInvoiceSignature.Verify(xml, d.SellerTax, trusted, now, checkRevocation);
        if (sign.Status == EInvSignStatus.Invalid) return new(d, sign, I18n.T("Chữ ký số không hợp lệ: {0} Yêu cầu nhà cung cấp gửi lại tệp gốc.", string.Join(" ", sign.Notes)));
        if (!string.IsNullOrEmpty(d.Currency) && !d.Currency.Equals("VND", StringComparison.OrdinalIgnoreCase)) return new(d, sign, I18n.T("Hóa đơn bằng {0} – chỉ nhận hóa đơn VND.", d.Currency));
        if (string.IsNullOrWhiteSpace(d.SellerTax) || !TaxCode.Same(d.SellerTax, vendorTax))
            return new(d, sign, I18n.T("MST người bán trong tệp ({0}) khác MST của nhà cung cấp ({1}).", d.SellerTax, vendorTax));

        if (d.RelatedKind == 2)
        {
            if (d.IsDecrease)
                return new(d, sign, I18n.T("Tệp là hóa đơn điều chỉnh giảm cho hóa đơn {0} {1}: kế toán ghi nhận thành hóa đơn ghi có (Hóa đơn → Nhận hóa đơn → Nhập từ file XML).", d.RelatedSeries, d.RelatedNo));
            if (string.IsNullOrWhiteSpace(f.InvoiceNo))
            {
                // điều chỉnh tăng: lập hóa đơn điều chỉnh tăng (chỉ mang số tiền chênh lệch) theo chênh lệch giá của đơn hàng
                if (d.Date == null || string.IsNullOrWhiteSpace(d.No)) return new(d, sign, I18n.T("Tệp thiếu số hoặc ngày hóa đơn."));
                f.PriceAdjustment = true; f.AdjustAmount = d.SubTotal; f.InvoiceNo = d.No.Trim(); f.Series = d.Series; f.InvoiceDate = d.Date.Value; f.VatAmount = d.Vat;
                f.Lines = new();
                return new(d, sign, null);
            }
            if (!f.PriceAdjustment) return new(d, sign, I18n.T("Tệp là hóa đơn điều chỉnh tăng – nhập ở mục hóa đơn điều chỉnh tăng của đơn hàng hoặc để trống số hóa đơn."));
        }
        else if (f.PriceAdjustment) return new(d, sign, I18n.T("Tệp không phải hóa đơn điều chỉnh (thiếu thông tin hóa đơn liên quan)."));

        if (string.IsNullOrWhiteSpace(f.InvoiceNo) && !f.PriceAdjustment)
        {
            // để trống: điền toàn bộ từ tệp, ghép dòng hóa đơn với dòng đơn hàng
            var map = EInvoiceMatcher.Match(d.Lines, po.Lines.ToList());
            var missing = d.Lines.Where((_, i) => map[i] == 0).Select(l => l.Name).ToList();
            if (missing.Count > 0) return new(d, sign, I18n.T("Chưa tự ghép được dòng «{0}» với đơn hàng – nhập số liệu hóa đơn bằng tay.", string.Join("», «", missing)));
            if (d.Date == null || string.IsNullOrWhiteSpace(d.No)) return new(d, sign, I18n.T("Tệp thiếu số hoặc ngày hóa đơn."));
            f.InvoiceNo = d.No.Trim(); f.Series = d.Series; f.InvoiceDate = d.Date.Value; f.VatAmount = d.Vat;
            f.Lines = d.Lines.Select((l, i) => new InvoiceLineInput { PurchaseOrderLineId = map[i], Quantity = l.Quantity, UnitPrice = l.UnitPrice }).ToList();
            return new(d, sign, null);
        }

        // đã nhập tay: số liệu phải khớp tệp
        var diffs = new List<string>();
        static string N(string? s) => (s ?? "").Trim().TrimStart('0').ToUpperInvariant();
        if (N(f.InvoiceNo) != N(d.No)) diffs.Add(I18n.T("số hóa đơn {0} ≠ {1} trong tệp", f.InvoiceNo, d.No));
        if (!string.IsNullOrWhiteSpace(d.Series) && N(f.Series) != N(d.Series)) diffs.Add(I18n.T("ký hiệu {0} ≠ {1} trong tệp", f.Series, d.Series));
        if (d.Date != null && f.InvoiceDate.Date != d.Date.Value.Date) diffs.Add(I18n.T("ngày {0} ≠ {1} trong tệp", f.InvoiceDate.ToString("dd/MM/yyyy"), d.Date.Value.ToString("dd/MM/yyyy")));
        if (!amountsFromXml)
        {
            var sub = f.PriceAdjustment ? Math.Round(f.AdjustAmount ?? 0, 0) : f.Lines.Where(l => l.Quantity > 0).Sum(l => Math.Round(l.Quantity * l.UnitPrice, 0));
            if (Math.Abs(sub - d.SubTotal) > Math.Max(2, f.Lines.Count)) diffs.Add(I18n.T("tiền hàng {0} ≠ {1} trong tệp", sub.ToMoney(), d.SubTotal.ToMoney()));
            if (f.VatAmount is decimal v && Math.Abs(v - d.Vat) > 2) diffs.Add(I18n.T("thuế GTGT {0} ≠ {1} trong tệp", v.ToMoney(), d.Vat.ToMoney()));
            if (f.VatAmount == null) f.VatAmount = d.Vat;   // không nhập thuế: lấy đúng số trên hóa đơn
        }
        return diffs.Count > 0 ? new(d, sign, I18n.T("Số liệu đã nhập khác tệp XML: {0}.", string.Join("; ", diffs))) : new(d, sign, null);
    }

    private static string N(string? s) => (s ?? "").Trim().TrimStart('0').ToUpperInvariant();

    /// <summary>Hóa đơn gốc mà tệp thay thế / điều chỉnh: cùng NCC, cùng số (bỏ số 0 đầu), ký hiệu trùng hoặc một bên chứa bên kia (có / không có số mẫu)</summary>
    public static async Task<Invoice?> FindOriginalAsync(Data.EProcDbContext db, int vendorId, EInvoiceData d)
    {
        var no = N(d.RelatedNo); if (no.Length == 0) return null;
        var series = N(d.RelatedSeries);
        var cands = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            db.Invoices.Where(i => i.VendorId == vendorId && i.Status != InvoiceStatus.Rejected && !i.IsPriceAdjustment && i.InvoiceNo.EndsWith(no)));
        return cands.Where(i => N(i.InvoiceNo) == no)
            .FirstOrDefault(i => series.Length == 0 || N(i.Series) is var s && (s == series || s.EndsWith(series) || series.EndsWith(s) && s.Length > 0));
    }

    public static string Label(EInvSignStatus s) => s switch
    {
        EInvSignStatus.Trusted => "Hợp lệ", EInvSignStatus.Unconfirmed => "Nguyên vẹn, chưa xác nhận đủ chứng thư", EInvSignStatus.Missing => "Không có chữ ký",
        EInvSignStatus.Invalid => "Không hợp lệ", _ => "Không kiểm được"
    };
}
