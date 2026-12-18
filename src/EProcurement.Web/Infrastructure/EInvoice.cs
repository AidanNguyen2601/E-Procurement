using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Mã số thuế Việt Nam: 10 số (doanh nghiệp) hoặc 13 số (đơn vị phụ thuộc: 10 số + "-" + 3 số). Chữ số thứ 10 là số kiểm tra.</summary>
public static class TaxCode
{
    private static readonly int[] Weights = { 31, 29, 23, 19, 17, 13, 7, 5, 3 };

    /// <summary>Bỏ dấu cách / gạch / dấu chấm để so sánh</summary>
    public static string Normalize(string? s) => new string((s ?? "").Where(char.IsDigit).ToArray());

    public static bool FormatOk(string? s) { var n = Normalize(s); return n.Length is 10 or 13; }

    /// <summary>Kiểm tra chữ số kiểm tra của 10 số đầu: c = 10 − (Σ dᵢ·wᵢ mod 11); không hợp lệ nếu kết quả là 10</summary>
    public static bool ChecksumOk(string? s)
    {
        var n = Normalize(s);
        if (n.Length is not (10 or 13)) return false;
        var sum = 0;
        for (var i = 0; i < 9; i++) sum += (n[i] - '0') * Weights[i];
        var c = 10 - sum % 11;
        return c is >= 0 and <= 9 && c == n[9] - '0';
    }

    public static bool Same(string? a, string? b) { var x = Normalize(a); var y = Normalize(b); return x.Length > 0 && x[..Math.Min(10, x.Length)] == y[..Math.Min(10, y.Length)] && (x.Length == y.Length || x.Length == 10 || y.Length == 10); }
}

public record EInvLine(string Name, string? Unit, decimal Quantity, decimal UnitPrice, decimal Amount, decimal? VatRate);

/// <summary>Dữ liệu đọc từ file XML hóa đơn điện tử (chữ ký số được kiểm riêng ở EInvoiceSignature)</summary>
public class EInvoiceData
{
    public string? Series { get; set; }
    public string? FormCode { get; set; }
    public string No { get; set; } = "";
    public DateTime? Date { get; set; }
    public string? Currency { get; set; }
    public string? SellerName { get; set; }
    public string? SellerTax { get; set; }
    public string? BuyerTax { get; set; }
    public decimal SubTotal { get; set; }
    public decimal Vat { get; set; }
    public decimal Total { get; set; }
    public bool HasSignature { get; set; }
    public List<EInvLine> Lines { get; set; } = new();
    public bool HasDiscountLines { get; set; }
    /// <summary>Tính chất theo thông tin hóa đơn liên quan (TTHDLQuan / TCHDon): 1 thay thế, 2 điều chỉnh; null = hóa đơn thường</summary>
    public int? RelatedKind { get; set; }
    public string? RelatedSeries { get; set; }
    public string? RelatedNo { get; set; }
    public DateTime? RelatedDate { get; set; }
    /// <summary>Điều chỉnh giảm: nhận biết qua số tiền âm (tiền hàng / tổng, hoặc mọi dòng ≤ 0)</summary>
    public bool IsDecrease => SubTotal < 0 || Total < 0 || Lines.Count > 0 && Lines.All(l => l.Amount <= 0) && Lines.Any(l => l.Amount < 0);
}

public static class EInvoiceXml
{
    private static XElement? Find(XContainer? p, string name) => p?.Descendants().FirstOrDefault(e => e.Name.LocalName == name);
    private static string? Txt(XContainer? p, string name) { var v = Find(p, name)?.Value.Trim(); return string.IsNullOrEmpty(v) ? null : v; }
    private static decimal Dec(XContainer? p, string name)
    {
        var v = Txt(p, name); if (v == null) return 0;
        return decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : 0;
    }

    /// <summary>Đọc XML hóa đơn điện tử theo cấu trúc HDon / DLHDon (không phụ thuộc không gian tên). Ném FormatException nếu không phải hóa đơn.</summary>
    public static EInvoiceData Parse(Stream xml)
    {
        XDocument doc;
        try
        {
            using var r = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersFromEntities = 0 });
            doc = XDocument.Load(r);
        }
        catch (XmlException ex) { throw new FormatException(I18n.T("File không phải XML hợp lệ: {0}", ex.Message)); }
        var root = doc.Root;
        if (root == null || Find(root, "DLHDon") == null && root.Name.LocalName != "HDon") throw new FormatException(I18n.T("Không phải file hóa đơn điện tử (thiếu HDon / DLHDon)."));
        // chỉ đọc trong DLHDon (phần được ký số): số liệu chèn thêm ngoài phần này không được dùng
        var body = root.Name.LocalName == "DLHDon" ? root : Find(root, "DLHDon") ?? root;
        var tt = Find(body, "TTChung"); var seller = Find(body, "NBan"); var buyer = Find(body, "NMua"); var pay = Find(body, "TToan");
        var d = new EInvoiceData
        {
            Series = Txt(tt, "KHHDon"), FormCode = Txt(tt, "KHMSHDon"), No = Txt(tt, "SHDon") ?? "", Currency = Txt(tt, "DVTTe"),
            SellerName = Txt(seller, "Ten"), SellerTax = Txt(seller, "MST"), BuyerTax = Txt(buyer, "MST"),
            SubTotal = Dec(pay, "TgTCThue"), Vat = Dec(pay, "TgTThue"), Total = Dec(pay, "TgTTTBSo"),
            HasSignature = root.Descendants().Any(e => e.Name.LocalName == "Signature" || e.Name.LocalName == "DSCKS" && e.HasElements)
        };
        if (DateTime.TryParse(Txt(tt, "NLap"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) d.Date = dt.Date;
        if (Find(tt, "TTHDLQuan") is { } rel && int.TryParse(Txt(rel, "TCHDon"), out var relKind) && relKind is 1 or 2)
        {
            d.RelatedKind = relKind; d.RelatedSeries = Txt(rel, "KHHDCLQuan"); d.RelatedNo = Txt(rel, "SHDCLQuan");
            if (DateTime.TryParse(Txt(rel, "NLHDCLQuan"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var rd)) d.RelatedDate = rd.Date;
        }
        foreach (var h in body.Descendants().Where(e => e.Name.LocalName == "HHDVu"))
        {
            var kind = Txt(h, "TChat");                       // 1 hàng hóa / dịch vụ, 2 khuyến mại, 3 chiết khấu thương mại, 4 ghi chú
            if (kind == "3") { d.HasDiscountLines = true; continue; }
            if (kind is "4") continue;
            var rate = Txt(h, "TSuat");
            d.Lines.Add(new EInvLine(Txt(h, "THHDVu") ?? "", Txt(h, "DVTinh"), Dec(h, "SLuong"), Dec(h, "DGia"), Dec(h, "ThTien"),
                rate != null && decimal.TryParse(rate.TrimEnd('%'), NumberStyles.Number, CultureInfo.InvariantCulture, out var vr) ? vr : null));
        }
        if (d.Total == 0) d.Total = d.SubTotal + d.Vat;
        if (d.SubTotal == 0) d.SubTotal = d.Lines.Sum(l => l.Amount);
        return d;
    }
}

/// <summary>Ghép dòng hóa đơn với dòng PO theo độ giống của tên hàng; còn lại ghép theo thứ tự nếu số dòng bằng nhau</summary>
public static class EInvoiceMatcher
{
    private static string Fold(string s)
    {
        var n = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in n) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c == 'đ' ? 'd' : c == 'Đ' ? 'D' : c);
        return sb.ToString().ToLowerInvariant();
    }

    private static HashSet<string> Tokens(string s) => Regex.Split(Fold(s), @"[^a-z0-9]+").Where(t => t.Length > 0).ToHashSet();

    public static double Similarity(string a, string b)
    {
        var x = Tokens(a); var y = Tokens(b);
        if (x.Count == 0 || y.Count == 0) return 0;
        return (double)x.Intersect(y).Count() / Math.Min(x.Count, y.Count) * 0.5 + (double)x.Intersect(y).Count() / x.Union(y).Count() * 0.5;
    }

    /// <summary>Trả về, cho từng dòng hóa đơn, mã dòng PO được ghép (0 = chưa ghép) – mỗi dòng PO chỉ được ghép một lần</summary>
    public static int[] Match(IReadOnlyList<EInvLine> lines, IReadOnlyList<PurchaseOrderLine> po, double threshold = 0.5)
    {
        var res = new int[lines.Count]; var used = new HashSet<int>();
        var pairs = (from i in Enumerable.Range(0, lines.Count) from p in po select (i, p, s: Similarity(lines[i].Name, p.Description)))
            .Where(x => x.s >= threshold).OrderByDescending(x => x.s).ToList();
        foreach (var (i, p, _) in pairs) if (res[i] == 0 && used.Add(p.Id)) res[i] = p.Id;
        if (lines.Count == po.Count)
        {
            var free = po.Where(p => !used.Contains(p.Id)).OrderBy(p => p.SortOrder).ToList(); var k = 0;
            for (var i = 0; i < lines.Count && k < free.Count; i++) if (res[i] == 0) { res[i] = free[k].Id; used.Add(free[k].Id); k++; }
        }
        return res;
    }
}
