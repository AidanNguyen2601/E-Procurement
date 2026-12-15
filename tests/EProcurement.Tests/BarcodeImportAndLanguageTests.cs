using EProcurement.Web.Infrastructure;

namespace EProcurement.Tests;

public class BarcodeImportAndLanguageTests
{
    private static List<ImportRow> Read(params string[][] data)
    {
        var sheet = new List<(int, string[])> { (1, new[] { "Mã hàng", "Tên hàng", "Nhóm", "ĐVT", "Mã vạch" }) };
        for (var i = 0; i < data.Length; i++) sheet.Add((i + 2, data[i]));
        var (rows, fatal) = ImportRules.Read(ImportKind.Items, sheet);
        Assert.Null(fatal);
        return rows;
    }

    [Fact]
    public void Barcode_column_is_read_and_optional()
    {
        var rows = Read(new[] { "A1", "Hàng A", "VPP", "Cái", "08934567890123" }, new[] { "A2", "Hàng B", "VPP", "Cái", "" });
        Assert.Equal("08934567890123", rows[0].Get("barcode")); // giữ số 0 đầu
        Assert.All(rows, r => Assert.True(r.Ok, string.Join("; ", r.Errors)));
    }

    [Fact]
    public void Barcode_duplicated_in_file_or_mangled_by_excel_is_rejected()
    {
        var rows = Read(
            new[] { "A1", "Hàng A", "VPP", "Cái", "ABC123" },
            new[] { "A2", "Hàng B", "VPP", "Cái", "abc123" },
            new[] { "A3", "Hàng C", "VPP", "Cái", "8.93457E+12" },
            new[] { "A4", "Hàng D", "VPP", "Cái", new string('1', 51) });
        Assert.True(rows[0].Ok);
        Assert.Contains(rows[1].Errors, e => e.Contains("dòng 2"));
        Assert.Contains(rows[2].Errors, e => e.Contains("số mũ"));
        Assert.False(rows[3].Ok);
    }

    [Theory]
    [InlineData("Kết quả chào hàng · đề xuất {0}")]
    [InlineData("{0} mặt hàng · hiệu lực từ {1:dd/MM/yyyy}")]
    [InlineData("Đàm phán hạng {0}: thành công")]
    [InlineData("Quý {0} · {1:0.##} {2} × {3} đ")]
    [InlineData("Lý do vượt giá: {0}")]
    [InlineData("{0}: cần {1} đ, còn {2} đ")]
    [InlineData("Số serial \"{0}\" bị trùng.")]
    public void Composed_server_messages_have_english(string vi)
    {
        Assert.True(I18n.En.TryGetValue(vi, out var en), vi);
        // bản dịch giữ đủ tham số
        for (var i = 0; i < 4; i++)
            Assert.Equal(vi.Contains("{" + i), en!.Contains("{" + i));
    }
}
