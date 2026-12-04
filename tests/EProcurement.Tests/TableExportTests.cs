using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;

namespace EProcurement.Tests;

public class TableExportTests
{
    private static TableExportRequest Req(string lang, string[] headers, params string[][] rows) => new() { Title = "T", Lang = lang, Headers = headers.ToList(), Rows = rows.Select(r => r.ToList()).ToList() };

    [Theory]
    [InlineData("1.234.567", "vi", 1234567, false)] [InlineData("1.234.567,5", "vi", 1234567.5, false)] [InlineData("12,5", "vi", 12.5, false)] [InlineData("1.234.567 đ", "vi", 1234567, false)]
    [InlineData("1,234,567", "en", 1234567, false)] [InlineData("1,234.5", "en", 1234.5, false)] [InlineData("-250.000", "vi", -250000, false)] [InlineData("85%", "vi", 85, true)] [InlineData("0", "vi", 0, false)] [InlineData("0,5", "vi", 0.5, false)]
    public void Numbers_follow_the_display_locale(string text, string lang, double expected, bool pct)
    {
        Assert.True(TableExport.TryNumber(text, lang == "en", out var v, out var p)); Assert.Equal((decimal)expected, v); Assert.Equal(pct, p);
    }

    [Theory]
    [InlineData("0312345671")] [InlineData("007")] [InlineData("0071345671")] [InlineData("12345678901234")] [InlineData("1.23")] [InlineData("12.34.56")] [InlineData("PO-2026-001")] [InlineData("")] [InlineData("1,2,3")]
    public void Identifiers_codes_and_malformed_numbers_stay_text(string text) => Assert.False(TableExport.TryNumber(text, false, out _, out _));

    [Fact]
    public void Dates_in_display_format_are_recognised()
    {
        Assert.True(TableExport.TryDate("15/06/2026", out var d)); Assert.Equal(new DateTime(2026, 6, 15), d);
        Assert.True(TableExport.TryDate("01/12/2026 09:30", out var t)); Assert.Equal(new DateTime(2026, 12, 1, 9, 30, 0), t);
        Assert.False(TableExport.TryDate("31/02/2026", out _)); Assert.False(TableExport.TryDate("2026", out _)); Assert.False(TableExport.TryDate("abc", out _));
    }

    [Fact]
    public void Columns_are_typed_only_when_every_cell_agrees()
    {
        var t = TableExport.Build(Req("vi", new[] { "Số", "Ngày", "Tiền", "Tỷ lệ", "MST", "Hỗn hợp" },
            new[] { "PO-1", "15/06/2026", "1.500.000 đ", "85%", "0312345671", "12" },
            new[] { "PO-2", "01/07/2026", "250.000 đ", "9,5%", "0100109106", "abc" },
            new[] { "PO-3", "", "–", "100%", "0101248141", "7" }));
        Assert.Equal(new[] { ColumnKind.Text, ColumnKind.Date, ColumnKind.Money, ColumnKind.Percent, ColumnKind.Text, ColumnKind.Text }, t.Columns.Select(c => c.Kind));
        Assert.Equal(new DateTime(2026, 6, 15), t.Rows[0][1]); Assert.Null(t.Rows[2][1]);
        Assert.Equal(1_500_000m, t.Rows[0][2]); Assert.Null(t.Rows[2][2]);
        Assert.Equal(0.85m, t.Rows[0][3]); Assert.Equal(0.095m, t.Rows[1][3]);
        Assert.Equal("0312345671", t.Rows[0][4]);                              // MST giữ nguyên chữ (số 0 đầu)
        Assert.Equal("12", t.Rows[0][5]);                                      // cột lẫn chữ → giữ chữ
    }

    [Fact]
    public void English_locale_uses_comma_thousands()
    {
        var t = TableExport.Build(Req("en", new[] { "Amount" }, new[] { "1,234,567" }, new[] { "2,500" }));
        Assert.Equal(ColumnKind.Money, t.Columns[0].Kind); Assert.Equal(1234567m, t.Rows[0][0]);
    }

    [Fact]
    public void Validation_rejects_empty_ragged_and_oversized_tables()
    {
        Assert.NotNull(TableExport.Validate(null)); Assert.NotNull(TableExport.Validate(Req("vi", Array.Empty<string>())));
        Assert.NotNull(TableExport.Validate(Req("vi", new[] { "a", "b" }, new[] { "1" })));
        Assert.Null(TableExport.Validate(Req("vi", new[] { "a" }, new[] { "1" })));
        var big = new TableExportRequest { Headers = new() { "a" }, Rows = Enumerable.Range(0, TableExport.MaxRows + 1).Select(_ => new List<string> { "x" }).ToList() };
        Assert.NotNull(TableExport.Validate(big));
    }

    [Fact]
    public void Control_characters_are_removed_and_long_cells_clipped_and_formulas_stay_text()
    {
        var t = TableExport.Build(Req("vi", new[] { "A\u0001" }, new[] { "=SUM(A1)\u0007" }, new[] { new string('x', 9000) }));
        Assert.Equal("A", t.Columns[0].Title); Assert.Equal("=SUM(A1)", t.Rows[0][0]); Assert.Equal(TableExport.MaxCell, ((string)t.Rows[1][0]!).Length);
        var xlsx = XlsxWriter.Write("T", null, new[] { t });
        using var z = new System.IO.Compression.ZipArchive(new MemoryStream(xlsx)); var sheet = z.Entries.First(e => e.FullName.Contains("sheet1.xml"));
        using var rd = new StreamReader(sheet.Open()); var xml = rd.ReadToEnd();
        Assert.DoesNotContain("<f>", xml);                                      // không có công thức thật trong file
    }
}
