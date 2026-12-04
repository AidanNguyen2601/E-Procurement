using System.Globalization;
using System.Text.RegularExpressions;
using EProcurement.Web.Infrastructure.Reporting;

namespace EProcurement.Web.Infrastructure;

/// <summary>Dữ liệu một bảng trên màn hình do trình duyệt gửi lên để xuất Excel (chỉ chữ hiển thị trong ô)</summary>
public class TableExportRequest
{
    public string? Title { get; set; }
    public string? Lang { get; set; }
    public List<string> Headers { get; set; } = new();
    public List<List<string>> Rows { get; set; } = new();
}

/// <summary>
/// Chuyển bảng chữ thành bảng Excel có kiểu: cột mà mọi ô đều là số / phần trăm / ngày thì ghi đúng kiểu (tính toán, sắp xếp được trong Excel);
/// mã định danh có số 0 đứng đầu (MST, số tài khoản, điện thoại) và chuỗi số quá dài giữ nguyên là chữ.
/// </summary>
public static class TableExport
{
    public const int MaxRows = 50_000, MaxCols = 80, MaxCell = 4_000;
    private static readonly string[] DateFormats = { "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yyyy HH:mm", "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy H:mm" };

    public static string? Validate(TableExportRequest? r)
    {
        if (r == null || r.Headers.Count == 0) return "Không có dữ liệu để xuất.";
        if (r.Headers.Count > MaxCols) return "Bảng có quá nhiều cột (tối đa 80).";
        if (r.Rows.Count > MaxRows) return "Bảng có quá nhiều dòng (tối đa 50.000) – lọc bớt trước khi xuất.";
        if (r.Rows.Any(x => x == null || x.Count != r.Headers.Count)) return "Dữ liệu bảng không đều số cột.";
        return null;
    }

    public static ReportTable Build(TableExportRequest r)
    {
        var en = string.Equals(r.Lang, "en", StringComparison.OrdinalIgnoreCase);
        var cols = r.Headers.Count; var t = new ReportTable { Title = Clip(r.Title ?? "Dữ liệu", 100) };
        var kinds = new ColumnKind[cols];
        for (var c = 0; c < cols; c++) kinds[c] = KindOf(r.Rows.Select(x => x[c]).ToList(), en);
        for (var c = 0; c < cols; c++) t.Columns.Add(new ReportColumn(Clip(Clean(r.Headers[c]), 200), kinds[c]));
        foreach (var row in r.Rows)
        {
            var cells = new object?[cols];
            for (var c = 0; c < cols; c++) cells[c] = Convert(Clip(Clean(row[c]), MaxCell), kinds[c], en);
            t.Rows.Add(cells);
        }
        return t;
    }

    private static string Clean(string? s) => Regex.Replace(s ?? "", @"[\u0000-\u0008\u000B\u000C\u000E-\u001F]", "").Replace(' ', ' ').Trim();
    private static string Clip(string s, int n) => s.Length <= n ? s : s[..n];

    private static ColumnKind KindOf(List<string> values, bool en)
    {
        var filled = values.Select(Clean).Where(v => v.Length > 0 && v != "–" && v != "—" && v != "-").ToList();
        if (filled.Count == 0) return ColumnKind.Text;
        if (filled.All(v => TryDate(v, out _))) return ColumnKind.Date;
        if (filled.All(v => TryNumber(v, en, out _, out var pct) && pct)) return ColumnKind.Percent;
        if (filled.All(v => TryNumber(v, en, out _, out _)))
            return filled.Any(v => v.Contains(en ? ',' : '.')) || filled.Any(v => TryNumber(v, en, out var n, out _) && Math.Abs(n) >= 1000) ? ColumnKind.Money : ColumnKind.Number;
        return ColumnKind.Text;
    }

    private static object? Convert(string v, ColumnKind kind, bool en)
    {
        if (v.Length == 0 || v is "–" or "—" or "-") return null;
        return kind switch
        {
            ColumnKind.Date => TryDate(v, out var d) ? d : v,
            ColumnKind.Percent => TryNumber(v, en, out var p, out _) ? p / 100m : v,
            ColumnKind.Money or ColumnKind.Number or ColumnKind.Days => TryNumber(v, en, out var n, out _) ? n : v,
            _ => v
        };
    }

    public static bool TryDate(string s, out DateTime d) =>
        DateTime.TryParseExact(s.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d.Year is >= 1900 and <= 2200;

    /// <summary>Số theo định dạng hiển thị: Việt "1.234.567,5" – Anh "1,234,567.5"; đuôi "đ" / "VND" / "%" được nhận. Mã bắt đầu bằng 0 và chuỗi số dài không phải số.</summary>
    public static bool TryNumber(string raw, bool en, out decimal value, out bool percent)
    {
        value = 0; percent = false;
        var s = raw.Trim();
        if (s.EndsWith("%")) { percent = true; s = s[..^1].Trim(); }
        else
        {
            foreach (var suf in new[] { " đ", "đ", " VND", " USD", " EUR" }) if (s.EndsWith(suf, StringComparison.Ordinal)) { s = s[..^suf.Length].Trim(); break; }
        }
        if (s.Length == 0 || s.Length > 24) return false;
        char grp = en ? ',' : '.', dec = en ? '.' : ',';
        var m = Regex.Match(s, $@"^(?<sign>[+\-−]?)(?<int>\d{{1,3}}(?:{Regex.Escape(grp.ToString())}\d{{3}})+|\d+)(?:{Regex.Escape(dec.ToString())}(?<frac>\d+))?$");
        if (!m.Success) return false;
        var intPart = m.Groups["int"].Value.Replace(grp.ToString(), "");
        var hasSep = m.Groups["int"].Value.Contains(grp) || m.Groups["frac"].Success;
        if (!hasSep && (intPart.Length > 1 && intPart[0] == '0' || intPart.Length > 12)) return false;   // mã: MST, số tài khoản, điện thoại
        if (intPart.Length > 1 && intPart[0] == '0') return false;
        var text = (m.Groups["sign"].Value is "-" or "−" ? "-" : "") + intPart + (m.Groups["frac"].Success ? "." + m.Groups["frac"].Value : "");
        return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
