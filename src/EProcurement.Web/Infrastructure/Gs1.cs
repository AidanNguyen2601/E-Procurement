using System.Globalization;
using System.Text.RegularExpressions;

namespace EProcurement.Web.Infrastructure;

/// <summary>Dữ liệu đọc từ mã GS1 (GS1-128 / GS1 DataMatrix): GTIN (01), số lô (10), hạn dùng (17), serial (21)</summary>
public record Gs1Data(string? Gtin, string? Lot, DateTime? Expiry, string? Serial);

/// <summary>
/// Tách mã GS1: dạng máy quét trả về (các mục độ dài thay đổi ngăn bằng ký tự GS, có thể có tiền tố ]C1 / ]d2 / ]Q3)
/// và dạng in trên nhãn có ngoặc «(01)…(17)…(10)…». Mã thường (EAN-13…) trả về null.
/// </summary>
public static class Gs1
{
    private const char Gs = '\u001d';
    // độ dài cố định của các mục hay gặp; mục không có ở đây là độ dài thay đổi (kết thúc bằng GS hoặc hết chuỗi)
    private static readonly Dictionary<string, int> Fixed = new() { ["00"] = 18, ["01"] = 14, ["02"] = 14, ["11"] = 6, ["12"] = 6, ["13"] = 6, ["15"] = 6, ["16"] = 6, ["17"] = 6, ["20"] = 2 };
    private static readonly HashSet<string> Variable = new() { "10", "21", "22", "30", "37", "240", "241", "250", "251", "400" };

    public static Gs1Data? Parse(string? raw)
    {
        var s = (raw ?? "").Trim();
        foreach (var p in new[] { "]C1", "]d2", "]Q3", "]e0" }) if (s.StartsWith(p, StringComparison.Ordinal)) { s = s[p.Length..]; break; }
        var ai = new Dictionary<string, string>();
        if (s.StartsWith('('))
        {
            foreach (Match m in Regex.Matches(s, @"\((\d{2,4})\)([^(]*)")) ai[m.Groups[1].Value] = m.Groups[2].Value.Trim();
        }
        else
        {
            // dạng thô chỉ chấp nhận khi bắt đầu bằng GTIN (01) hoặc SSCC (00), để không nhầm với mã vạch thường
            if (!(s.StartsWith("01") && s.Length >= 16) && !(s.StartsWith("00") && s.Length >= 20)) return null;
            var i = 0;
            while (i < s.Length)
            {
                if (s[i] == Gs) { i++; continue; }
                var key = i + 2 <= s.Length ? s.Substring(i, 2) : "";
                if (Fixed.TryGetValue(key, out var len))
                {
                    if (i + 2 + len > s.Length) return null;
                    ai[key] = s.Substring(i + 2, len); i += 2 + len; continue;
                }
                var key3 = i + 3 <= s.Length ? s.Substring(i, 3) : "";
                var k = Variable.Contains(key) ? key : Variable.Contains(key3) ? key3 : null;
                if (k == null) break;   // mục chưa biết: dừng, giữ phần đã đọc
                var end = s.IndexOf(Gs, i + k.Length); if (end < 0) end = s.Length;
                ai[k] = s[(i + k.Length)..end]; i = end;
            }
        }
        if (ai.Count == 0 || !ai.ContainsKey("01") && !ai.ContainsKey("10") && !ai.ContainsKey("17")) return null;
        return new Gs1Data(ai.GetValueOrDefault("01"), Clean(ai.GetValueOrDefault("10")), Date(ai.GetValueOrDefault("17")), Clean(ai.GetValueOrDefault("21")));
    }

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    /// <summary>YYMMDD; DD = 00 nghĩa là ngày cuối tháng</summary>
    public static DateTime? Date(string? v)
    {
        if (v is not { Length: 6 } || !int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out _)) return null;
        int y = 2000 + int.Parse(v[..2]), m = int.Parse(v[2..4]), d = int.Parse(v[4..]);
        if (m is < 1 or > 12) return null;
        var last = DateTime.DaysInMonth(y, m);
        return d == 0 ? new DateTime(y, m, last) : d <= last ? new DateTime(y, m, d) : null;
    }

    /// <summary>Các mã vạch có thể lưu cho mặt hàng ứng với GTIN (GTIN-14 có số 0 đầu ↔ EAN-13 / UPC-12)</summary>
    public static string[] BarcodeCandidates(string gtin)
    {
        var t = gtin.TrimStart('0');
        return new[] { gtin, t, t.PadLeft(13, '0'), t.PadLeft(12, '0') }.Where(x => x.Length > 0).Distinct().ToArray();
    }

    /// <summary>Mã dùng để tra mặt hàng: GTIN nếu là mã GS1, còn lại giữ nguyên</summary>
    public static string[] LookupCodes(string? raw)
    {
        var code = (raw ?? "").Trim();
        return Parse(code) is { Gtin: { } g } ? BarcodeCandidates(g) : new[] { code };
    }
}
