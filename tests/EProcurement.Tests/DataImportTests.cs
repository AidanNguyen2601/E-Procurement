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

public class DataImportNewKindsTests
{
    private static IReadOnlyList<(int, string[])> Sheet(params string[][] rows) => rows.Select((r, i) => (i + 1, r)).ToList();

    [Theory]
    [InlineData("05/01/2026", 2026, 1, 5)]
    [InlineData("5/1/2026", 2026, 1, 5)]
    [InlineData("2026-01-05", 2026, 1, 5)]
    [InlineData("2026-01-05T00:00:00", 2026, 1, 5)]
    [InlineData("05-01-2026", 2026, 1, 5)]
    [InlineData("05.01.2026", 2026, 1, 5)]
    [InlineData("46027", 2026, 1, 5)]          // số serial Excel
    [InlineData("46027.75", 2026, 1, 5)]
    public void Dates_in_common_formats_and_excel_serials(string s, int y, int m, int d) => Assert.Equal(new DateTime(y, m, d), ImportRules.ParseDate(s));

    [Theory] [InlineData("")] [InlineData("abc")] [InlineData("31/02/2026")] [InlineData("0")] [InlineData("99999999")]
    public void Not_a_date(string s) => Assert.Null(ImportRules.ParseDate(s));

    [Fact]
    public void Templates_round_trip_for_new_kinds()
    {
        foreach (var kind in new[] { ImportKind.Contracts, ImportKind.Pos, ImportKind.Stock })
        {
            using var ms = new MemoryStream(ImportRules.Template(kind));
            var (rows, fatal) = ImportRules.Read(kind, XlsxReader.Read(ms));
            Assert.Null(fatal); Assert.Single(rows); Assert.True(rows[0].Ok, kind + ": " + string.Join("; ", rows[0].Errors));
        }
    }

    [Fact]
    public void Contract_rules()
    {
        var hdr = new[] { "Số hợp đồng", "Tên hợp đồng", "Mã số thuế NCC", "Giá trị (trước VAT)", "Ngày ký", "Hiệu lực đến", "Trạng thái", "VAT (%)" };
        var (rows, _) = ImportRules.Read(ImportKind.Contracts, Sheet(hdr,
            new[] { "HD1", "A", "0100000001", "1.000.000", "05/01/2026", "31/12/2026", "", "10" },
            new[] { "HD2", "B", "0100000001", "1", "05/01/2026", "01/01/2026", "", "" },              // kết thúc trước bắt đầu
            new[] { "HD3", "C", "0100000001", "-5", "05/01/2026", "31/12/2026", "", "" },
            new[] { "HD4", "D", "0100000001", "1", "ngày xấu", "31/12/2026", "", "" },
            new[] { "HD5", "E", "0100000001", "1", "05/01/2026", "31/12/2026", "Hủy bỏ", "" },
            new[] { "HD6", "F", "0100000001", "1", "05/01/2026", "31/12/2026", "Đã hoàn thành", "150" },
            new[] { "hd1", "G", "0100000001", "1", "05/01/2026", "31/12/2026", "", "" }));
        Assert.True(rows[0].Ok);
        Assert.False(rows[1].Ok); Assert.False(rows[2].Ok); Assert.False(rows[3].Ok); Assert.False(rows[4].Ok); Assert.False(rows[5].Ok);   // VAT 150 lỗi
        Assert.Contains(rows[6].Errors, e => e.Contains("Trùng với dòng"));
        Assert.Equal(1, ImportRules.ContractStatusOf("Đang hiệu lực")); Assert.Equal(2, ImportRules.ContractStatusOf("đã hoàn thành")); Assert.Null(ImportRules.ContractStatusOf("x"));
    }

    [Fact]
    public void Po_rules_allow_repeated_numbers_and_check_quantities()
    {
        var hdr = new[] { "Số PO", "Mã số thuế NCC", "Ngày đặt", "Ngày giao", "Diễn giải", "Số lượng đặt", "Đơn giá (trước VAT)", "Số lượng đã nhận" };
        var (rows, _) = ImportRules.Read(ImportKind.Pos, Sheet(hdr,
            new[] { "PO1", "0100000001", "10/11/2026", "30/12/2026", "Hàng A", "10", "1000", "4" },
            new[] { "PO1", "0100000001", "10/11/2026", "30/12/2026", "Hàng B", "5", "2000", "" },      // cùng PO: không bị đánh dấu trùng
            new[] { "PO2", "0100000001", "10/11/2026", "01/11/2026", "Hàng C", "1", "1", "" },         // giao trước đặt
            new[] { "PO3", "0100000001", "10/11/2026", "30/12/2026", "Hàng D", "0", "1", "" },         // số lượng 0
            new[] { "PO4", "0100000001", "10/11/2026", "30/12/2026", "Hàng E", "5", "1", "6" }));      // nhận vượt
        Assert.True(rows[0].Ok); Assert.True(rows[1].Ok);
        Assert.False(rows[2].Ok); Assert.False(rows[3].Ok); Assert.False(rows[4].Ok);
    }

    [Fact]
    public void Stock_rules()
    {
        var hdr = new[] { "Mã hàng", "Tồn đầu kỳ", "Theo dõi từ ngày", "Thời gian giao hàng (ngày)", "Điểm đặt hàng lại" };
        var (rows, _) = ImportRules.Read(ImportKind.Stock, Sheet(hdr,
            new[] { "A", "250", "01/01/2027", "14", "100" }, new[] { "B", "-1", "", "", "" }, new[] { "C", "5", "xx", "", "" }, new[] { "D", "5", "", "400", "" }, new[] { "A", "1", "", "", "" }));
        Assert.True(rows[0].Ok); Assert.False(rows[1].Ok); Assert.False(rows[2].Ok); Assert.False(rows[3].Ok);
        Assert.Contains(rows[4].Errors, e => e.Contains("Trùng với dòng"));
    }
}

public class DataImportMilestoneTests
{
    private static IReadOnlyList<(int, string[])> Sheet(params string[][] rows) => rows.Select((r, i) => (i + 1, r)).ToList();

    [Fact]
    public void Milestone_template_round_trips_and_types_are_parsed()
    {
        using var ms = new MemoryStream(ImportRules.Template(ImportKind.Milestones));
        var (rows, fatal) = ImportRules.Read(ImportKind.Milestones, XlsxReader.Read(ms));
        Assert.Null(fatal); Assert.Single(rows); Assert.True(rows[0].Ok, string.Join("; ", rows[0].Errors));
        Assert.Equal(1, ImportRules.MilestoneTypeOf("Tạm ứng")); Assert.Equal(3, ImportRules.MilestoneTypeOf("")); Assert.Equal(3, ImportRules.MilestoneTypeOf("Đợt thanh toán")); Assert.Null(ImportRules.MilestoneTypeOf("khác"));
    }

    [Fact]
    public void Milestone_row_rules()
    {
        var hdr = new[] { "Số hợp đồng", "Tên đợt", "Loại", "Tỷ lệ (% giá trị HĐ)", "Dự kiến" };
        var (rows, _) = ImportRules.Read(ImportKind.Milestones, Sheet(hdr,
            new[] { "HD1", "Đợt 1", "Tạm ứng", "30", "31/03/2026" },
            new[] { "HD1", "Đợt 2", "", "0", "" },                 // tỷ lệ 0
            new[] { "HD1", "Đợt 3", "", "101", "" },
            new[] { "HD1", "Đợt 4", "Lạ", "10", "" },
            new[] { "HD1", "Đợt 5", "", "10", "ngày sai" },
            new[] { "hd1", "đợt 1", "", "10", "" }));            // trùng (không phân biệt hoa thường / dấu)
        Assert.True(rows[0].Ok); Assert.False(rows[1].Ok); Assert.False(rows[2].Ok); Assert.False(rows[3].Ok); Assert.False(rows[4].Ok);
        Assert.Contains(rows[5].Errors, e => e.Contains("Trùng với dòng"));
    }

    [Fact]
    public void Contract_optional_columns_are_validated()
    {
        var hdr = new[] { "Số hợp đồng", "Tên hợp đồng", "Mã số thuế NCC", "Giá trị (trước VAT)", "Ngày ký", "Hiệu lực đến", "Giữ lại mỗi đợt (%)", "Giữ lại tối đa (%)", "Bảo đảm thực hiện (đ)", "Bảo lãnh hiệu lực đến", "Hết hạn bảo hành" };
        var (rows, _) = ImportRules.Read(ImportKind.Contracts, Sheet(hdr,
            new[] { "A", "t", "0100000001", "1", "05/01/2026", "31/12/2026", "5", "5", "50.000.000", "31/03/2027", "31/12/2027" },
            new[] { "B", "t", "0100000001", "1", "05/01/2026", "31/12/2026", "150", "", "", "", "" },
            new[] { "C", "t", "0100000001", "1", "05/01/2026", "31/12/2026", "", "", "-1", "", "" },
            new[] { "D", "t", "0100000001", "1", "05/01/2026", "31/12/2026", "", "", "", "xx", "" },
            new[] { "E", "t", "0100000001", "1", "05/01/2026", "31/12/2026", "", "", "100", "", "" }));
        Assert.True(rows[0].Ok); Assert.False(rows[1].Ok); Assert.False(rows[2].Ok); Assert.False(rows[3].Ok);
        Assert.True(rows[4].Ok); Assert.Single(rows[4].Warnings);                          // có tiền bảo lãnh nhưng thiếu ngày hiệu lực → cảnh báo
    }
}

public class DataImportContractExtrasTests
{
    private static IReadOnlyList<(int, string[])> Sheet(params string[][] rows) => rows.Select((r, i) => (i + 1, r)).ToList();

    [Fact]
    public void Templates_round_trip_for_the_new_kinds()
    {
        foreach (var kind in new[] { ImportKind.Guarantees, ImportKind.Clauses, ImportKind.PriceFormula, ImportKind.PriceAdjustments })
        {
            using var ms = new MemoryStream(ImportRules.Template(kind));
            var (rows, fatal) = ImportRules.Read(kind, XlsxReader.Read(ms));
            Assert.Null(fatal); Assert.Single(rows); Assert.True(rows[0].Ok, kind + ": " + string.Join("; ", rows[0].Errors));
        }
    }

    [Theory]
    [InlineData("Bảo lãnh tạm ứng", 1)] [InlineData("tạm ứng", 1)] [InlineData("Bảo lãnh bảo hành", 2)] [InlineData("Bảo hành", 2)] [InlineData("Bảo lãnh thực hiện", 3)]
    public void Guarantee_types(string s, int expected) => Assert.Equal(expected, ImportRules.GuaranteeTypeOf(s));

    [Fact]
    public void Unknown_guarantee_type_and_adjustment_status() { Assert.Null(ImportRules.GuaranteeTypeOf("khác")); Assert.Equal(1, ImportRules.AdjustmentStatusOf("")); Assert.Equal(2, ImportRules.AdjustmentStatusOf("Đã duyệt")); Assert.Null(ImportRules.AdjustmentStatusOf("Từ chối")); }

    [Fact]
    public void Parse_period_indices_names_are_accent_insensitive_and_strict()
    {
        var (v, err) = ImportRules.ParseIndices("Vật liệu=112; Nhân công = 105,5\nMáy=98.2");
        Assert.Null(err); Assert.Equal(112m, v["vat lieu"]); Assert.Equal(105.5m, v["nhan cong"]); Assert.Equal(98.2m, v["may"]);
        Assert.NotNull(ImportRules.ParseIndices("Vật liệu").Error);          // thiếu =
        Assert.NotNull(ImportRules.ParseIndices("A=0").Error);               // phải > 0
        Assert.NotNull(ImportRules.ParseIndices("A=1; a=2").Error);          // lặp
        Assert.NotNull(ImportRules.ParseIndices("=5").Error);
    }

    [Fact]
    public void Guarantee_rows()
    {
        var hdr = new[] { "Số hợp đồng", "Loại bảo lãnh", "Giá trị", "Số bảo lãnh", "Hiệu lực đến" };
        var (rows, _) = ImportRules.Read(ImportKind.Guarantees, Sheet(hdr,
            new[] { "HD1", "Bảo lãnh tạm ứng", "150.000.000", "BL1", "30/06/2026" },
            new[] { "HD1", "Bảo lãnh lạ", "1", "", "30/06/2026" }, new[] { "HD1", "Bảo hành", "0", "", "30/06/2026" }, new[] { "HD1", "Bảo hành", "5", "", "không phải ngày" },
            new[] { "hd1", "Tạm ứng", "1", "bl1", "01/01/2027" }));            // cùng hợp đồng + loại + số bảo lãnh (không phân biệt hoa thường)
        Assert.True(rows[0].Ok); Assert.False(rows[1].Ok); Assert.False(rows[2].Ok); Assert.False(rows[3].Ok);
        Assert.Contains(rows[4].Errors, e => e.Contains("Trùng với dòng"));
    }

    [Fact]
    public void Price_formula_and_adjustment_rows()
    {
        var (f, _) = ImportRules.Read(ImportKind.PriceFormula, Sheet(new[] { "Số hợp đồng", "Thành phần", "Tỷ trọng (0–1)", "Chỉ số gốc" },
            new[] { "HD1", "Vật liệu", "0,4", "100" }, new[] { "HD1", "Nhân công", "1,5", "100" }, new[] { "HD1", "Máy", "0.2", "0" }, new[] { "HD1", "VẬT LIỆU", "0.1", "100" }));
        Assert.True(f[0].Ok); Assert.False(f[1].Ok); Assert.False(f[2].Ok); Assert.Contains(f[3].Errors, e => e.Contains("Trùng với dòng"));
        var (a, _) = ImportRules.Read(ImportKind.PriceAdjustments, Sheet(new[] { "Số hợp đồng", "Kỳ điều chỉnh", "Giá trị kỳ (trước VAT)", "Chỉ số kỳ", "Trạng thái" },
            new[] { "HD1", "Quý 1", "200.000.000", "Vật liệu=112; Nhân công=105", "" }, new[] { "HD1", "Quý 2", "0", "A=1", "" }, new[] { "HD1", "Quý 3", "1", "sai dạng", "" }, new[] { "HD1", "Quý 4", "1", "A=1", "Từ chối" }));
        Assert.True(a[0].Ok); Assert.False(a[1].Ok); Assert.False(a[2].Ok); Assert.False(a[3].Ok);
    }

    [Fact]
    public void Contract_penalty_and_advance_recovery_columns()
    {
        var hdr = new[] { "Số hợp đồng", "Tên hợp đồng", "Mã số thuế NCC", "Giá trị (trước VAT)", "Ngày ký", "Hiệu lực đến", "Phạt chậm giao (%/ngày)", "Mức phạt tối đa (%)", "Bắt đầu thu hồi tạm ứng (% lũy kế)", "Thu hồi hết tạm ứng (% lũy kế)" };
        string[] Row(string no, string pen, string cap, string s, string e) => new[] { no, "t", "0100000001", "1", "05/01/2026", "31/12/2026", pen, cap, s, e };
        var (rows, _) = ImportRules.Read(ImportKind.Contracts, Sheet(hdr, Row("A", "0,5", "10", "20", "80"), Row("B", "6", "", "", ""), Row("C", "0.1", "150", "", ""), Row("D", "", "", "70", "30"), Row("E", "", "", "", "")));
        Assert.True(rows[0].Ok); Assert.False(rows[1].Ok); Assert.False(rows[2].Ok); Assert.False(rows[3].Ok); Assert.True(rows[4].Ok);
    }
}

public class DataImportContractOperationsTests
{
    private static IReadOnlyList<(int, string[])> Sheet(params string[][] rows) => rows.Select((r, i) => (i + 1, r)).ToList();

    [Fact]
    public void Templates_round_trip_for_obligations_kpis_readings_and_service_entries()
    {
        foreach (var kind in new[] { ImportKind.Obligations, ImportKind.Kpis, ImportKind.KpiReadings, ImportKind.ServiceEntries })
        {
            using var ms = new MemoryStream(ImportRules.Template(kind));
            var (rows, fatal) = ImportRules.Read(kind, XlsxReader.Read(ms));
            Assert.Null(fatal); Assert.Single(rows); Assert.True(rows[0].Ok, kind + ": " + string.Join("; ", rows[0].Errors));
        }
    }

    [Theory]
    [InlineData("", 1)] [InlineData("Đang hiệu lực", 1)] [InlineData("Đã hoàn thành", 2)] [InlineData("Chấm dứt", 3)] [InlineData("Đã thanh lý", 4)] [InlineData("thanh lý", 4)]
    public void Closed_contract_statuses_are_accepted(string s, int expected) => Assert.Equal(expected, ImportRules.ContractStatusOf(s));

    [Fact]
    public void Status_party_and_yes_no_helpers()
    {
        Assert.Equal(2, ImportRules.ObligationPartyOf("")); Assert.Equal(1, ImportRules.ObligationPartyOf("Bên mua")); Assert.Null(ImportRules.ObligationPartyOf("khác"));
        Assert.Equal(1, ImportRules.ObligationStatusOf("Đang chờ")); Assert.Equal(2, ImportRules.ObligationStatusOf("Đã hoàn thành")); Assert.Equal(3, ImportRules.ObligationStatusOf("Miễn – hủy"));
        Assert.Equal(2, ImportRules.ServiceEntryStatusOf("")); Assert.Equal(1, ImportRules.ServiceEntryStatusOf("Nháp")); Assert.Null(ImportRules.ServiceEntryStatusOf("Hủy"));
    }

    [Fact]
    public void Obligation_rows()
    {
        var hdr = new[] { "Số hợp đồng", "Nghĩa vụ", "Hạn", "Lặp lại (tháng)", "Trạng thái", "Ghi chú" };
        var (rows, _) = ImportRules.Read(ImportKind.Obligations, Sheet(hdr,
            new[] { "HD1", "Báo cáo bảo trì", "30/09/2026", "3", "", "" },
            new[] { "HD1", "Đào tạo", "30/10/2026", "61", "", "" },                      // lặp quá 60
            new[] { "HD1", "Gia hạn bảo lãnh", "ngày xấu", "", "", "" },
            new[] { "HD1", "Nghĩa vụ miễn", "30/10/2026", "", "Miễn – hủy", "" },         // thiếu lý do
            new[] { "HD1", "Nghĩa vụ miễn 2", "30/10/2026", "", "Miễn – hủy", "Hai bên thỏa thuận bỏ" },
            new[] { "HD1", "Trạng thái lạ", "30/10/2026", "", "Hủy bỏ hẳn", "" },
            new[] { "hd1", "báo cáo bảo trì", "30/09/2026", "", "", "" }));                // trùng (cùng hạn)
        Assert.True(rows[0].Ok); Assert.False(rows[1].Ok); Assert.False(rows[2].Ok); Assert.False(rows[3].Ok); Assert.True(rows[4].Ok); Assert.False(rows[5].Ok);
        Assert.Contains(rows[6].Errors, e => e.Contains("Trùng với dòng"));
    }

    [Fact]
    public void Kpi_and_reading_rows()
    {
        var (k, _) = ImportRules.Read(ImportKind.Kpis, Sheet(new[] { "Số hợp đồng", "Chỉ tiêu", "Mục tiêu", "Càng cao càng tốt", "Phạt mỗi kỳ không đạt (%)" },
            new[] { "HD1", "Giao đúng hạn", "95", "Có", "0,5" }, new[] { "HD1", "Thời gian xử lý", "abc", "", "" }, new[] { "HD1", "Lạ", "1", "có thể", "" }, new[] { "HD1", "Phạt cao", "1", "", "150" }, new[] { "HD1", "giao đúng hạn", "90", "", "" }));
        Assert.True(k[0].Ok); Assert.False(k[1].Ok); Assert.False(k[2].Ok); Assert.False(k[3].Ok); Assert.Contains(k[4].Errors, e => e.Contains("Trùng với dòng"));
        var (r, _) = ImportRules.Read(ImportKind.KpiReadings, Sheet(new[] { "Số hợp đồng", "Chỉ tiêu", "Kỳ đo", "Kết quả" },
            new[] { "HD1", "Giao đúng hạn", "2026-10", "92" }, new[] { "HD1", "Giao đúng hạn", "2026-11", "x" }, new[] { "HD1", "GIAO ĐÚNG HẠN", "2026-10", "93" }));
        Assert.True(r[0].Ok); Assert.False(r[1].Ok); Assert.Contains(r[2].Errors, e => e.Contains("Trùng với dòng"));
    }

    [Fact]
    public void Service_entry_rows_allow_repeated_numbers_and_check_dates_quantities()
    {
        var hdr = new[] { "Số biên bản", "Số hợp đồng", "Kỳ từ ngày", "Kỳ đến ngày", "Tiêu đề", "Mô tả hạng mục", "Số lượng", "Đơn giá", "Đạt yêu cầu" };
        var (rows, _) = ImportRules.Read(ImportKind.ServiceEntries, Sheet(hdr,
            new[] { "NT1", "HD1", "01/10/2026", "31/10/2026", "Tháng 10", "Bảo trì mạng", "1", "12.000.000", "Có" },
            new[] { "NT1", "HD1", "01/10/2026", "31/10/2026", "Tháng 10", "Thay thiết bị", "2", "500.000", "Không" },     // cùng biên bản: không bị đánh dấu trùng
            new[] { "NT2", "HD1", "31/10/2026", "01/10/2026", "Ngược", "x", "1", "1", "" },                                  // kỳ ngược
            new[] { "NT3", "HD1", "01/10/2026", "31/10/2026", "Số lượng 0", "x", "0", "1", "" },
            new[] { "NT4", "HD1", "01/10/2026", "31/10/2026", "Đạt lạ", "x", "1", "1", "có thể" }));
        Assert.True(rows[0].Ok); Assert.True(rows[1].Ok); Assert.False(rows[2].Ok); Assert.False(rows[3].Ok); Assert.False(rows[4].Ok);
    }
}
