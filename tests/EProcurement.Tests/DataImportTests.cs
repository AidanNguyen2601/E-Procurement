using EProcurement.Web.Infrastructure;
using Xunit;

namespace EProcurement.Tests;

public class DataImportTests
{
    private static IReadOnlyList<(int, string[])> Sheet(params string[][] rows) => rows.Select((r, i) => (i + 1, r)).ToList();

    [Theory]
    [InlineData("78000", 78000)]
    [InlineData("78.000", 78000)]
    [InlineData("1.234.567", 1234567)]
    [InlineData("1,234,567", 1234567)]
    [InlineData("1.234.567,5", 1234567.5)]
    [InlineData("1,234,567.5", 1234567.5)]
    [InlineData("1,5", 1.5)]
    [InlineData("1.5", 1.5)]
    [InlineData("0.125", 0.125)]
    [InlineData("120000000 đ", 120000000)]
    [InlineData("1.5E6", 1500000)]
    public void Numbers_in_vietnamese_and_english_notation(string s, double expected) => Assert.Equal((decimal)expected, ImportRules.ParseNumber(s));

    [Theory] [InlineData("abc")] [InlineData("")] [InlineData("12a")]
    public void Not_a_number(string s) => Assert.Null(ImportRules.ParseNumber(s));

    [Fact]
    public void Norm_strips_diacritics_case_and_punctuation()
    {
        Assert.Equal("ma so thue", ImportRules.Norm("  Mã số thuế "));
        Assert.Equal("don vi tinh", ImportRules.Norm("Đơn vị tính"));
        Assert.Equal("ngan sach truoc vat", ImportRules.Norm("Ngân sách (trước VAT)"));
    }

    [Fact]
    public void Template_round_trips_through_the_reader_for_every_kind()
    {
        foreach (var kind in new[] { ImportKind.Vendors, ImportKind.Items, ImportKind.Budgets })
        {
            using var ms = new MemoryStream(ImportRules.Template(kind));
            var (rows, fatal) = ImportRules.Read(kind, XlsxReader.Read(ms));
            Assert.Null(fatal);
            Assert.Single(rows);                         // dòng ví dụ
            Assert.True(rows[0].Ok, string.Join("; ", rows[0].Errors));
        }
    }

    [Fact]
    public void Header_is_found_below_title_rows_and_aliases_are_accepted()
    {
        var (rows, fatal) = ImportRules.Read(ImportKind.Items, Sheet(
            new[] { "Danh mục hàng hóa công ty" }, new[] { "" },
            new[] { "MA", "Ten hang", "Nhom", "DVT", "Gia" },
            new[] { "A-1", "Bút bi", "VPP", "Cây", "3.500" }));
        Assert.Null(fatal);
        Assert.Equal(4, rows[0].Line);
        Assert.True(rows[0].Ok);
        Assert.Equal(3500m, ImportRules.ParseNumber(rows[0].Get("price")));
    }

    [Fact]
    public void Missing_required_column_or_header_is_fatal()
    {
        Assert.Contains("Thiếu cột bắt buộc", ImportRules.Read(ImportKind.Items, Sheet(new[] { "Mã hàng", "Tên hàng hóa / dịch vụ", "Đơn vị tính" }, new[] { "A", "B", "C" })).Fatal);
        Assert.Contains("Không thấy dòng tiêu đề", ImportRules.Read(ImportKind.Vendors, Sheet(new[] { "a", "b" }, new[] { "c", "d" })).Fatal);
        Assert.Contains("không có dòng dữ liệu", ImportRules.Read(ImportKind.Budgets, Sheet(new[] { "Năm", "Phòng ban", "Ngân sách (trước VAT)" })).Fatal);
    }

    [Fact]
    public void Vendor_rules_check_tax_code_email_and_required_fields()
    {
        var hdr = new[] { "Tên nhà cung cấp", "Mã số thuế", "Nhóm hàng", "Email" };
        var (rows, _) = ImportRules.Read(ImportKind.Vendors, Sheet(hdr,
            new[] { "Cty A", "0101248141", "VPP", "a@b.vn" },
            new[] { "Cty B", "123", "VPP", "a@b.vn" },
            new[] { "Cty C", "0101248141-001", "VPP", "khong-hop-le" },
            new[] { "", "0101248141", "", "" },
            new[] { "Cty E", "101248142", "VPP", "" }));
        Assert.True(rows[0].Ok);
        Assert.Contains(rows[1].Errors, e => e.Contains("Mã số thuế"));
        Assert.Contains(rows[2].Errors, e => e.Contains("Email"));
        Assert.Contains(rows[3].Errors, e => e.Contains("Tên")) ; Assert.Contains(rows[3].Errors, e => e.Contains("Nhóm hàng"));
        Assert.True(rows[4].Ok); Assert.Equal("0101248142", rows[4].Get("tax")); Assert.Single(rows[4].Warnings);   // Excel bỏ số 0 đầu
    }

    [Fact]
    public void Duplicates_inside_the_file_are_flagged_on_the_later_row()
    {
        var (rows, _) = ImportRules.Read(ImportKind.Items, Sheet(new[] { "Mã hàng", "Tên hàng", "Nhóm", "ĐVT" },
            new[] { "x-1", "A", "VPP", "Cái" }, new[] { "X-1", "B", "VPP", "Cái" }));
        Assert.True(rows[0].Ok);
        Assert.Contains(rows[1].Errors, e => e.Contains("Trùng với dòng"));
        var (b, _) = ImportRules.Read(ImportKind.Budgets, Sheet(new[] { "Năm", "Phòng ban", "Nhóm", "Ngân sách" },
            new[] { "2027", "Phòng A", "VPP", "100" }, new[] { "2027", "phòng a", "vpp", "200" }, new[] { "2027", "Phòng A", "", "200" }));
        Assert.True(b[0].Ok); Assert.False(b[1].Ok); Assert.True(b[2].Ok);
    }

    [Fact]
    public void Item_and_budget_numbers_and_flags_are_validated()
    {
        var (i, _) = ImportRules.Read(ImportKind.Items, Sheet(new[] { "Mã hàng", "Tên hàng", "Nhóm", "ĐVT", "Giá", "Kiểm tra chất lượng" },
            new[] { "A", "n", "VPP", "c", "-5", "Có" }, new[] { "B", "n", "VPP", "c", "abc", "" }, new[] { "C", "n", "VPP", "c", "10", "có thể" }, new[] { "D", "n", "VPP", "c", "1.250.000", "không" }));
        Assert.False(i[0].Ok); Assert.False(i[1].Ok); Assert.False(i[2].Ok); Assert.True(i[3].Ok);
        var (b, _) = ImportRules.Read(ImportKind.Budgets, Sheet(new[] { "Năm", "Phòng ban", "Ngân sách" },
            new[] { "1999", "A", "1" }, new[] { "2027.5", "B", "1" }, new[] { "2027", "C", "-1" }, new[] { "2027", "D", "1.000.000.000" }));
        Assert.False(b[0].Ok); Assert.False(b[1].Ok); Assert.False(b[2].Ok); Assert.True(b[3].Ok);
    }

    [Theory] [InlineData("Có", true)] [InlineData("x", true)] [InlineData("Không", false)] [InlineData("0", false)] [InlineData("", null)] [InlineData("có thể", null)]
    public void Yes_no(string s, bool? expected) => Assert.Equal(expected, ImportRules.ParseYesNo(s));

    [Fact]
    public void Category_lists_split_on_semicolons_and_dedupe() => Assert.Equal(new[] { "VPP", "IT", "Vật tư" }, ImportRules.SplitList("VPP; IT ;vpp; Vật tư;"));
}
