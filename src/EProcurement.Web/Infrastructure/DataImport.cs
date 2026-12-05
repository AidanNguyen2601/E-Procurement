using System.Globalization;
using System.Text;
using EProcurement.Web.Infrastructure.Reporting;

namespace EProcurement.Web.Infrastructure;

public enum ImportKind { Vendors = 1, Items = 2, Budgets = 3 }

/// <summary>Một cột của file nhập: Key dùng nội bộ, Title là tiêu đề trong file mẫu, Aliases là các tên gọi khác vẫn được nhận</summary>
public record ImportColumn(string Key, string Title, bool Required, string Hint, string Example, params string[] Aliases);

/// <summary>Một dòng dữ liệu đã đọc từ file: giá trị theo khóa cột, kèm lỗi / cảnh báo phát hiện được</summary>
public class ImportRow
{
    public int Line { get; init; }
    public Dictionary<string, string> V { get; init; } = new();
    public List<string> Errors { get; } = new();
    public List<string> Warnings { get; } = new();
    public string Get(string key) => V.TryGetValue(key, out var s) ? s.Trim() : "";
    public bool Ok => Errors.Count == 0;
}

/// <summary>Quy tắc nhập dữ liệu nền từ Excel: nhận diện dòng tiêu đề, đọc số kiểu Việt / Anh, kiểm tra từng dòng (chưa tra cơ sở dữ liệu)</summary>
public static class ImportRules
{
    public const int MaxFileBytes = 8 * 1024 * 1024;

    public static IReadOnlyList<ImportColumn> Columns(ImportKind kind) => kind switch
    {
        ImportKind.Vendors => new ImportColumn[]
        {
            new("code", "Mã NCC", false, "Để trống để hệ thống tự cấp (NCC001, …)", "NCC101", "ma"),
            new("name", "Tên nhà cung cấp", true, "Tối đa 200 ký tự", "Công ty TNHH Văn phòng phẩm Hồng Hà", "ten", "ten ncc"),
            new("tax", "Mã số thuế", true, "10 số, hoặc 13 số cho đơn vị phụ thuộc", "0101248141", "mst"),
            new("cats", "Nhóm hàng", true, "Mã hoặc tên nhóm hàng; nhiều nhóm cách nhau dấu ;", "VPP; IT", "nhom", "nhom hang cung cap"),
            new("address", "Địa chỉ", false, "", "12 Lê Lợi, Hà Nội", "dia chi"),
            new("phone", "Điện thoại", false, "", "02438123456", "dien thoai", "sdt"),
            new("email", "Email", false, "", "kinhdoanh@honghavn.example", "mail"),
            new("contact", "Người liên hệ", false, "", "Nguyễn Văn An", "lien he"),
            new("contactphone", "SĐT người liên hệ", false, "", "0912345678", "sdt lien he", "dien thoai lien he"),
            new("bankname", "Ngân hàng", false, "", "Vietcombank", "ngan hang"),
            new("bank", "Số tài khoản", false, "", "0011001234567", "so tk", "tai khoan"),
            new("terms", "Điều khoản thanh toán", false, "", "Thanh toán 30 ngày sau khi nhận hàng và hóa đơn", "dieu khoan"),
            new("sector", "Lĩnh vực kinh doanh", false, "", "Văn phòng phẩm", "linh vuc"),
            new("note", "Ghi chú", false, "", "", "ghi chu"),
        },
        ImportKind.Items => new ImportColumn[]
        {
            new("code", "Mã hàng", true, "Tối đa 30 ký tự, không trùng", "VPP-001", "ma"),
            new("name", "Tên hàng hóa / dịch vụ", true, "Tối đa 200 ký tự", "Giấy A4 Double A 70gsm", "ten", "ten hang"),
            new("cat", "Nhóm hàng", true, "Mã hoặc tên nhóm hàng", "VPP", "nhom"),
            new("unit", "Đơn vị tính", true, "Ví dụ: Cái, Ram, Bộ", "Ram", "dvt", "don vi"),
            new("price", "Giá tham khảo", false, "Số, không kèm chữ", "78000", "gia", "don gia"),
            new("spec", "Quy cách / thông số", false, "", "500 tờ/ram", "quy cach", "thong so"),
            new("origin", "Xuất xứ", false, "", "Thái Lan", "xuat xu"),
            new("brand", "Thương hiệu", false, "", "Double A", "thuong hieu"),
            new("inspect", "Kiểm tra chất lượng khi nhận", false, "Có / Không", "Không", "kiem tra chat luong", "kiem tra"),
        },
        ImportKind.Budgets => new ImportColumn[]
        {
            new("year", "Năm", true, "2000–2100", "2027", "nam"),
            new("dept", "Phòng ban", true, "Đúng tên phòng ban trong Danh mục dùng chung", "Phòng Hành chính", "phong ban", "bo phan"),
            new("cat", "Nhóm hàng", false, "Để trống = ngân sách chung của phòng ban", "VPP", "nhom"),
            new("amount", "Ngân sách (trước VAT)", true, "Số tiền đồng, không âm", "120000000", "ngan sach", "so tien"),
            new("note", "Ghi chú", false, "", "", "ghi chu"),
        },
        _ => Array.Empty<ImportColumn>()
    };

    public static string KindTitle(ImportKind k) => k switch { ImportKind.Vendors => "Nhà cung cấp", ImportKind.Items => "Hàng hóa / dịch vụ", ImportKind.Budgets => "Ngân sách năm", _ => "" };

    /// <summary>Chữ thường, bỏ dấu tiếng Việt và ký tự không phải chữ / số – để so tên cột, tên nhóm hàng</summary>
    public static string Norm(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var d = s.Trim().Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            else if (char.IsWhiteSpace(ch) && sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().Trim();
    }

    /// <summary>Tìm dòng tiêu đề (dòng đầu có ≥ 2 tên cột nhận ra, gồm mọi cột bắt buộc) rồi đọc các dòng dữ liệu bên dưới. Fatal ≠ null: không dùng được file.</summary>
    public static (List<ImportRow> Rows, string? Fatal) Read(ImportKind kind, IReadOnlyList<(int Line, string[] Cols)> sheet)
    {
        var cols = Columns(kind);
        var lookup = new Dictionary<string, string>();
        foreach (var c in cols) { lookup[Norm(c.Title)] = c.Key; foreach (var a in c.Aliases) lookup.TryAdd(Norm(a), c.Key); }
        int headerAt = -1; Dictionary<int, string> map = new();
        for (var i = 0; i < Math.Min(sheet.Count, 30); i++)
        {
            var m = new Dictionary<int, string>();
            for (var j = 0; j < sheet[i].Cols.Length; j++)
                if (lookup.TryGetValue(Norm(sheet[i].Cols[j]), out var key) && !m.ContainsValue(key)) m[j] = key;
            if (m.Count >= 2) { headerAt = i; map = m; break; }
        }
        if (headerAt < 0) return (new(), "Không thấy dòng tiêu đề. Dùng file mẫu (nút «Tải file mẫu») và giữ nguyên tên cột.");
        var missing = cols.Where(c => c.Required && !map.ContainsValue(c.Key)).Select(c => c.Title).ToList();
        if (missing.Count > 0) return (new(), "Thiếu cột bắt buộc: " + string.Join(", ", missing) + ".");
        var rows = new List<ImportRow>();
        for (var i = headerAt + 1; i < sheet.Count; i++)
        {
            var v = new Dictionary<string, string>();
            foreach (var (j, key) in map) if (j < sheet[i].Cols.Length) v[key] = (sheet[i].Cols[j] ?? "").Trim();
            if (v.Values.All(string.IsNullOrWhiteSpace)) continue;
            rows.Add(new ImportRow { Line = sheet[i].Line, V = v });
        }
        if (rows.Count == 0) return (rows, "File không có dòng dữ liệu nào dưới dòng tiêu đề.");
        foreach (var r in rows) Validate(kind, r);
        MarkDuplicatesInFile(kind, rows);
        return (rows, null);
    }

    /// <summary>Đọc số theo cả kiểu Việt (1.234.567,5) lẫn Anh (1,234,567.5) và số thuần (1234567.5); null nếu không phải số</summary>
    public static decimal? ParseNumber(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim().Replace(" ", "").Replace(" ", "").Replace("đ", "").Replace("₫", "");
        if (t.Length == 0 || !t.All(ch => char.IsDigit(ch) || ch is '.' or ',' or '-' or 'E' or 'e' or '+')) return null;
        int dots = t.Count(c => c == '.'), commas = t.Count(c => c == ',');
        string norm;
        if (dots > 0 && commas > 0) norm = t.LastIndexOf('.') > t.LastIndexOf(',') ? t.Replace(",", "") : t.Replace(".", "").Replace(',', '.');
        else if (commas > 0) norm = commas == 1 && t.Length - t.IndexOf(',') - 1 != 3 ? t.Replace(',', '.') : t.Replace(",", "");
        else if (dots > 1) norm = t.Replace(".", "");
        else if (dots == 1 && t.Length - t.IndexOf('.') - 1 == 3 && !t.StartsWith("0.") && t.TrimStart('-').IndexOf('.') is > 0 and <= 3 && !t.Contains('E') && !t.Contains('e')) norm = t.Replace(".", "");
        else norm = t;
        return decimal.TryParse(norm, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    public static bool? ParseYesNo(string? s)
    {
        var n = Norm(s);
        if (n.Length == 0) return null;
        if (n is "co" or "x" or "yes" or "y" or "true" or "1" or "dung") return true;
        if (n is "khong" or "no" or "n" or "false" or "0" or "sai") return false;
        return null;
    }

    public static List<string> SplitList(string? s) =>
        (s ?? "").Split(new[] { ';', '|', '\n', '/' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>MST do Excel đổi thành số thường mất số 0 đầu (101248141 → 0101248141): bù lại và cảnh báo</summary>
    public static string FixTaxCode(string raw, out bool padded)
    {
        padded = false;
        var t = raw.Trim();
        if (t.Length == 9 && t.All(char.IsDigit)) { padded = true; return "0" + t; }
        if (t.Length == 12 && t.All(char.IsDigit)) { padded = true; return "0" + t; }
        return t;
    }

    private static void Len(ImportRow r, string key, string label, int max) { if (r.Get(key).Length > max) r.Errors.Add($"{label} dài quá {max} ký tự"); }

    public static void Validate(ImportKind kind, ImportRow r)
    {
        foreach (var c in Columns(kind)) if (c.Required && r.Get(c.Key).Length == 0) r.Errors.Add($"Thiếu «{c.Title}»");
        switch (kind)
        {
            case ImportKind.Vendors:
                Len(r, "code", "Mã NCC", 20); Len(r, "name", "Tên", 200); Len(r, "address", "Địa chỉ", 300); Len(r, "phone", "Điện thoại", 20);
                Len(r, "email", "Email", 150); Len(r, "contact", "Người liên hệ", 150); Len(r, "contactphone", "SĐT người liên hệ", 20);
                Len(r, "bank", "Số tài khoản", 30); Len(r, "bankname", "Ngân hàng", 100); Len(r, "terms", "Điều khoản thanh toán", 200); Len(r, "sector", "Lĩnh vực", 200); Len(r, "note", "Ghi chú", 1000);
                if (r.Get("tax").Length > 0)
                {
                    var fixedTax = FixTaxCode(r.Get("tax"), out var padded);
                    if (!TaxCode.FormatOk(fixedTax)) r.Errors.Add("Mã số thuế phải gồm 10 số (hoặc 13 số cho đơn vị phụ thuộc)");
                    else { r.V["tax"] = fixedTax; if (padded) r.Warnings.Add("Mã số thuế thiếu số 0 đầu (Excel đã bỏ) – đã tự bù"); }
                }
                if (r.Get("email").Length > 0 && !LooksLikeEmail(r.Get("email"))) r.Errors.Add("Email không hợp lệ");
                break;
            case ImportKind.Items:
                Len(r, "code", "Mã hàng", 30); Len(r, "name", "Tên hàng", 200); Len(r, "unit", "Đơn vị tính", 30); Len(r, "spec", "Quy cách", 1000); Len(r, "origin", "Xuất xứ", 100); Len(r, "brand", "Thương hiệu", 100);
                if (r.Get("price").Length > 0) { var p = ParseNumber(r.Get("price")); if (p == null || p < 0 || p > 100_000_000_000m) r.Errors.Add("Giá tham khảo phải là số từ 0 đến 100 tỷ"); }
                if (r.Get("inspect").Length > 0 && ParseYesNo(r.Get("inspect")) == null) r.Errors.Add("«Kiểm tra chất lượng» chỉ nhận Có / Không");
                break;
            case ImportKind.Budgets:
                if (r.Get("year").Length > 0) { var y = ParseNumber(r.Get("year")); if (y == null || y != Math.Floor(y.Value) || y < 2000 || y > 2100) r.Errors.Add("Năm phải là số nguyên từ 2000 đến 2100"); }
                if (r.Get("amount").Length > 0) { var a = ParseNumber(r.Get("amount")); if (a == null || a < 0 || a > 1_000_000_000_000m) r.Errors.Add("Ngân sách phải là số không âm, tối đa 1.000 tỷ"); }
                Len(r, "dept", "Phòng ban", 100); Len(r, "note", "Ghi chú", 500);
                break;
        }
    }

    private static bool LooksLikeEmail(string s)
    {
        var at = s.IndexOf('@');
        return at > 0 && at == s.LastIndexOf('@') && s.IndexOf('.', at) > at + 1 && !s.EndsWith('.') && !s.Contains(' ');
    }

    /// <summary>Khóa trùng nội bộ trong file: NCC theo MST, hàng theo mã, ngân sách theo năm + phòng + nhóm</summary>
    public static string? DedupKey(ImportKind kind, ImportRow r) => kind switch
    {
        ImportKind.Vendors => r.Get("tax").Length > 0 ? TaxCode.Normalize(r.Get("tax")) : null,
        ImportKind.Items => r.Get("code").Length > 0 ? r.Get("code").ToUpperInvariant() : null,
        ImportKind.Budgets => r.Get("year").Length > 0 && r.Get("dept").Length > 0 ? $"{(int?)ParseNumber(r.Get("year"))}|{Norm(r.Get("dept"))}|{Norm(r.Get("cat"))}" : null,
        _ => null
    };

    private static void MarkDuplicatesInFile(ImportKind kind, List<ImportRow> rows)
    {
        var seen = new Dictionary<string, int>();
        foreach (var r in rows)
        {
            var k = DedupKey(kind, r);
            if (k == null) continue;
            if (seen.TryGetValue(k, out var first)) r.Errors.Add($"Trùng với dòng {first} trong cùng file");
            else seen[k] = r.Line;
        }
        if (kind != ImportKind.Vendors) return;
        var codes = new Dictionary<string, int>();
        foreach (var r in rows.Where(x => x.Get("code").Length > 0))
        {
            var k = r.Get("code").ToUpperInvariant();
            if (codes.TryGetValue(k, out var first)) r.Errors.Add($"Mã NCC trùng với dòng {first} trong cùng file");
            else codes[k] = r.Line;
        }
    }

    /// <summary>File mẫu .xlsx: một dòng tiêu đề + một dòng ví dụ, kèm dòng giải thích ở đầu</summary>
    public static byte[] Template(ImportKind kind)
    {
        var cols = Columns(kind);
        var t = new ReportTable
        {
            Title = "Mẫu nhập: " + KindTitle(kind),
            Note = "Cột bắt buộc: " + string.Join(", ", cols.Where(c => c.Required).Select(c => c.Title)) + ". Xóa dòng ví dụ trước khi nhập. " + string.Join(" · ", cols.Where(c => c.Hint.Length > 0).Select(c => c.Title + ": " + c.Hint)),
            Columns = cols.Select(c => new ReportColumn(c.Title)).ToList(),
            Rows = new List<object?[]> { cols.Select(c => (object?)c.Example).ToArray() }
        };
        return XlsxWriter.Write("Mẫu nhập: " + KindTitle(kind), null, new[] { t });
    }
}
