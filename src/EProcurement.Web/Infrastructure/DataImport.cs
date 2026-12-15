using System.Globalization;
using System.Text;
using EProcurement.Web.Infrastructure.Reporting;

namespace EProcurement.Web.Infrastructure;

public enum ImportKind { Vendors = 1, Items = 2, Budgets = 3, Contracts = 4, Pos = 5, Stock = 6, Milestones = 7, Guarantees = 8, Clauses = 9, PriceFormula = 10, PriceAdjustments = 11, Obligations = 12, Kpis = 13, KpiReadings = 14, ServiceEntries = 15 }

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
            new("barcode", "Mã vạch", false, "Tối đa 50 ký tự, không trùng; định dạng ô là Văn bản để giữ số 0 đầu", "8934567890123", "ma vach", "barcode"),
        },
        ImportKind.Budgets => new ImportColumn[]
        {
            new("year", "Năm", true, "2000–2100", "2027", "nam"),
            new("dept", "Phòng ban", true, "Đúng tên phòng ban trong Danh mục dùng chung", "Phòng Hành chính", "phong ban", "bo phan"),
            new("cat", "Nhóm hàng", false, "Để trống = ngân sách chung của phòng ban", "VPP", "nhom"),
            new("amount", "Ngân sách (trước VAT)", true, "Số tiền đồng, không âm", "120000000", "ngan sach", "so tien"),
            new("note", "Ghi chú", false, "", "", "ghi chu"),
        },
        ImportKind.Contracts => new ImportColumn[]
        {
            new("number", "Số hợp đồng", true, "Tối đa 30 ký tự, không trùng", "HD-2026-001", "so hd", "ma hd"),
            new("title", "Tên hợp đồng", true, "Tối đa 200 ký tự", "Hợp đồng cung cấp văn phòng phẩm 2026", "ten", "ten hd"),
            new("tax", "Mã số thuế NCC", true, "NCC phải có sẵn trong hệ thống (nhập NCC trước)", "0313456714", "mst", "mst ncc"),
            new("value", "Giá trị (trước VAT)", true, "Số tiền đồng, không âm", "500000000", "gia tri", "gia tri hd"),
            new("vat", "VAT (%)", false, "0–100, mặc định 10", "10", "thue", "vat"),
            new("signed", "Ngày ký", true, "dd/MM/yyyy", "05/01/2026", "ngay ky"),
            new("start", "Hiệu lực từ", false, "dd/MM/yyyy, mặc định = ngày ký", "05/01/2026", "tu ngay", "hieu luc tu"),
            new("end", "Hiệu lực đến", true, "dd/MM/yyyy, không trước ngày bắt đầu", "31/12/2026", "den ngay", "hieu luc den"),
            new("terms", "Điều khoản thanh toán", false, "", "Thanh toán 30 ngày sau khi nhận hóa đơn", "dieu khoan"),
            new("framework", "Hợp đồng khung", false, "Có / Không", "Không", "hd khung"),
            new("status", "Trạng thái", false, "Đang hiệu lực (mặc định) / Đã hoàn thành / Chấm dứt / Đã thanh lý (hợp đồng cũ đã đóng, không nhận mốc thanh toán, bảo lãnh… sau đó)", "Đang hiệu lực", "tinh trang"),
            new("retention", "Giữ lại mỗi đợt (%)", false, "0–100, mặc định 0", "5", "giu lai"),
            new("retcap", "Giữ lại tối đa (%)", false, "0–100, mặc định 5", "5", "giu lai toi da"),
            new("secamount", "Bảo đảm thực hiện (đ)", false, "Số tiền bảo lãnh thực hiện hợp đồng", "50000000", "bao dam thuc hien", "bao lanh"),
            new("secref", "Số bảo lãnh", false, "", "BL-0001", "so bao lanh"),
            new("secexpiry", "Bảo lãnh hiệu lực đến", false, "dd/MM/yyyy", "31/03/2027", "bao lanh den"),
            new("warranty", "Hết hạn bảo hành", false, "dd/MM/yyyy", "31/12/2027", "bao hanh"),
            new("penalty", "Phạt chậm giao (%/ngày)", false, "0–5, mặc định 0,1", "0.1", "phat cham giao", "phat"),
            new("pencap", "Mức phạt tối đa (%)", false, "0–100, mặc định 8", "8", "phat toi da"),
            new("advstart", "Bắt đầu thu hồi tạm ứng (% lũy kế)", false, "0–100, mặc định 0", "0", "thu hoi tam ung tu"),
            new("advend", "Thu hồi hết tạm ứng (% lũy kế)", false, "0–100, mặc định 100; không nhỏ hơn mức bắt đầu", "100", "thu hoi het"),
        },
        ImportKind.Pos => new ImportColumn[]
        {
            new("number", "Số PO", true, "Mỗi PO nhiều dòng thì lặp số PO ở từng dòng; tối đa 30 ký tự", "PO-CU-0001", "so po", "ma po"),
            new("tax", "Mã số thuế NCC", true, "NCC phải có sẵn trong hệ thống", "0313456714", "mst", "mst ncc"),
            new("orderdate", "Ngày đặt", true, "dd/MM/yyyy", "10/11/2026", "ngay dat"),
            new("deliverydate", "Ngày giao", true, "dd/MM/yyyy, không trước ngày đặt", "30/12/2026", "ngay giao"),
            new("vat", "VAT (%)", false, "0–100, mặc định 10; phải giống nhau ở mọi dòng của PO", "10", "thue", "vat"),
            new("terms", "Điều khoản thanh toán", false, "", "Thanh toán 30 ngày", "dieu khoan"),
            new("item", "Mã hàng", false, "Để trống nếu không có trong danh mục", "VPP-001", "ma hang"),
            new("desc", "Diễn giải", true, "Tên hàng / dịch vụ, tối đa 300 ký tự", "Giấy A4 Double A 70gsm", "dien giai", "ten hang"),
            new("unit", "Đơn vị tính", false, "", "Ram", "dvt", "don vi"),
            new("qty", "Số lượng đặt", true, "Số dương", "100", "so luong", "sl"),
            new("price", "Đơn giá (trước VAT)", true, "Số không âm", "78000", "don gia", "gia"),
            new("received", "Số lượng đã nhận", false, "Mặc định 0; không vượt số lượng đặt", "40", "da nhan", "sl da nhan"),
            new("note", "Ghi chú", false, "", "", "ghi chu"),
        },
        ImportKind.Stock => new ImportColumn[]
        {
            new("item", "Mã hàng", true, "Mặt hàng phải có trong danh mục", "VPP-001", "ma", "ma hang"),
            new("opening", "Tồn đầu kỳ", true, "Số không âm", "250", "ton dau", "ton dau ky"),
            new("trackfrom", "Theo dõi từ ngày", false, "dd/MM/yyyy, mặc định hôm nay", "01/01/2027", "tu ngay"),
            new("reorder", "Điểm đặt hàng lại", false, "Số không âm", "100", "diem dat lai"),
            new("safety", "Tồn an toàn", false, "Số không âm", "50", "ton an toan"),
            new("reorderqty", "Số lượng đặt mỗi lần", false, "Số không âm", "200", "sl dat"),
            new("lead", "Thời gian giao hàng (ngày)", false, "0–365, mặc định 14", "14", "thoi gian giao"),
            new("note", "Ghi chú", false, "", "", "ghi chu"),
        },
        ImportKind.Milestones => new ImportColumn[]
        {
            new("contract", "Số hợp đồng", true, "Hợp đồng phải đang hiệu lực và có sẵn trong hệ thống", "HD-2026-001", "so hd", "hop dong"),
            new("name", "Tên đợt", true, "Tối đa 200 ký tự", "Đợt 1 – tạm ứng", "ten", "dot"),
            new("type", "Loại", false, "Đợt thanh toán (mặc định) hoặc Tạm ứng", "Tạm ứng", "loai"),
            new("percent", "Tỷ lệ (% giá trị HĐ)", true, "Lớn hơn 0, tối đa 100; tổng các đợt của một hợp đồng không quá 100%", "30", "ty le", "%"),
            new("due", "Dự kiến", false, "dd/MM/yyyy", "31/03/2026", "du kien", "han"),
            new("condition", "Điều kiện thanh toán", false, "Tối đa 500 ký tự", "Sau khi ký hợp đồng và có bảo lãnh tạm ứng", "dieu kien"),
        },
        ImportKind.Guarantees => new ImportColumn[]
        {
            new("contract", "Số hợp đồng", true, "Hợp đồng phải có sẵn trong hệ thống", "HD-2026-001", "so hd", "hop dong"),
            new("type", "Loại bảo lãnh", true, "Bảo lãnh tạm ứng / Bảo lãnh bảo hành / Bảo lãnh thực hiện", "Bảo lãnh tạm ứng", "loai"),
            new("amount", "Giá trị", true, "Số tiền đồng, lớn hơn 0", "150000000", "gia tri", "so tien"),
            new("ref", "Số bảo lãnh", false, "Tối đa 100 ký tự", "BL-TU-0001", "so bao lanh"),
            new("bank", "Ngân hàng phát hành", false, "", "Vietcombank", "ngan hang"),
            new("expiry", "Hiệu lực đến", true, "dd/MM/yyyy", "30/06/2026", "het han", "hieu luc den"),
            new("released", "Đã giải tỏa ngày", false, "dd/MM/yyyy; để trống nếu chưa giải tỏa", "", "giai toa"),
            new("note", "Ghi chú", false, "", "", "ghi chu"),
        },
        ImportKind.Clauses => new ImportColumn[]
        {
            new("contract", "Số hợp đồng", true, "Hợp đồng phải có sẵn trong hệ thống", "HD-2026-001", "so hd", "hop dong"),
            new("title", "Tiêu đề điều khoản", true, "Tối đa 200 ký tự", "Phạt vi phạm chất lượng", "tieu de", "dieu khoan"),
            new("text", "Nội dung", true, "Tối đa 4000 ký tự (ví dụ mức phạt chi tiết, điều kiện áp dụng, thời hạn khắc phục)", "Hàng không đạt chất lượng phải đổi trong 7 ngày; quá hạn phạt 0,5% giá trị lô hàng mỗi ngày, tối đa 8%.", "noi dung"),
        },
        ImportKind.PriceFormula => new ImportColumn[]
        {
            new("contract", "Số hợp đồng", true, "Hợp đồng đơn giá điều chỉnh phải có sẵn trong hệ thống", "HD-2026-001", "so hd", "hop dong"),
            new("name", "Thành phần", true, "Ví dụ Vật liệu, Nhân công, Máy thi công; tối đa 100 ký tự", "Vật liệu", "thanh phan", "ten"),
            new("weight", "Tỷ trọng (0–1)", true, "Lớn hơn 0 và không quá 1 (0,4 = 40%); tổng các thành phần của hợp đồng không quá 1, phần còn lại là phần cố định", "0.4", "ty trong"),
            new("base", "Chỉ số gốc", true, "Lớn hơn 0 (chỉ số giá tại thời điểm ký)", "100", "chi so goc", "chi so"),
        },
        ImportKind.PriceAdjustments => new ImportColumn[]
        {
            new("contract", "Số hợp đồng", true, "Hợp đồng phải đã có công thức điều chỉnh giá (nhập công thức trước)", "HD-2026-001", "so hd", "hop dong"),
            new("period", "Kỳ điều chỉnh", true, "Ví dụ Quý 1/2026; tối đa 100 ký tự", "Quý 1/2026", "ky", "ky dieu chinh"),
            new("base", "Giá trị kỳ (trước VAT)", true, "Giá trị khối lượng của kỳ theo đơn giá hợp đồng, lớn hơn 0", "200000000", "gia tri ky", "gia tri"),
            new("indices", "Chỉ số kỳ", true, "Đủ mọi thành phần của công thức, dạng Tên=giá trị; Tên=giá trị", "Vật liệu=112; Nhân công=105", "chi so ky"),
            new("status", "Trạng thái", false, "Chờ duyệt (mặc định) / Đã duyệt – chỉ nhập «Đã duyệt» cho kỳ chưa thanh toán ở hệ thống cũ", "Chờ duyệt", "tinh trang"),
            new("note", "Ghi chú / nguồn chỉ số", false, "Tối đa 1000 ký tự", "Chỉ số công bố của Bộ Xây dựng", "ghi chu", "nguon"),
        },
        ImportKind.Obligations => new ImportColumn[]
        {
            new("contract", "Số hợp đồng", true, "Hợp đồng đang hiệu lực / đã hoàn thành", "HD-2026-001", "so hd", "hop dong"),
            new("title", "Nghĩa vụ", true, "Tối đa 250 ký tự", "Nộp báo cáo bảo trì định kỳ", "nghia vu", "ten"),
            new("party", "Bên thực hiện", false, "Nhà cung cấp (mặc định) / Bên mua", "Nhà cung cấp", "ben thuc hien"),
            new("due", "Hạn", true, "dd/MM/yyyy", "30/09/2026", "han"),
            new("repeat", "Lặp lại (tháng)", false, "0–60, 0 = một lần; lặp lại sau khi hoàn thành", "3", "lap lai"),
            new("owner", "Người phụ trách (tên đăng nhập)", false, "Tên đăng nhập của người dùng nội bộ", "buyer", "nguoi phu trach", "phu trach"),
            new("status", "Trạng thái", false, "Đang chờ (mặc định) / Đã hoàn thành / Miễn – hủy (phải có ghi chú lý do)", "Đang chờ", "tinh trang"),
            new("completed", "Ngày hoàn thành", false, "dd/MM/yyyy; mặc định = hạn nếu đã hoàn thành", "", "ngay hoan thanh"),
            new("note", "Ghi chú", false, "Tối đa 500 ký tự", "", "ghi chu"),
        },
        ImportKind.Kpis => new ImportColumn[]
        {
            new("contract", "Số hợp đồng", true, "Hợp đồng đang hiệu lực / đã hoàn thành", "HD-2026-001", "so hd", "hop dong"),
            new("name", "Chỉ tiêu", true, "Tối đa 200 ký tự", "Tỷ lệ giao đúng hạn", "chi tieu", "ten"),
            new("unit", "Đơn vị", false, "Tối đa 30 ký tự", "%", "don vi"),
            new("target", "Mục tiêu", true, "Số", "95", "muc tieu"),
            new("higher", "Càng cao càng tốt", false, "Có (mặc định) / Không (ví dụ thời gian xử lý)", "Có", "cang cao cang tot"),
            new("penalty", "Phạt mỗi kỳ không đạt (%)", false, "0–100 (% giá trị hợp đồng), mặc định 0", "0.5", "phat"),
        },
        ImportKind.KpiReadings => new ImportColumn[]
        {
            new("contract", "Số hợp đồng", true, "Hợp đồng đang hiệu lực / đã hoàn thành", "HD-2026-001", "so hd", "hop dong"),
            new("kpi", "Chỉ tiêu", true, "Tên chỉ tiêu đã có của hợp đồng (nhập chỉ tiêu trước)", "Tỷ lệ giao đúng hạn", "chi tieu", "kpi"),
            new("period", "Kỳ đo", true, "Ví dụ 2026-11 hoặc Quý 4/2026; tối đa 50 ký tự", "2026-10", "ky do", "ky"),
            new("value", "Kết quả", true, "Số", "92", "ket qua", "gia tri"),
            new("note", "Ghi chú", false, "Tối đa 500 ký tự", "", "ghi chu"),
        },
        ImportKind.ServiceEntries => new ImportColumn[]
        {
            new("number", "Số biên bản", true, "Mỗi biên bản nhiều dòng thì lặp thông tin chung ở từng dòng; tối đa 30 ký tự, không trùng", "NTDV-0001", "so bien ban", "so"),
            new("contract", "Số hợp đồng", true, "Hợp đồng đang hiệu lực / đã hoàn thành", "HD-2026-001", "so hd", "hop dong"),
            new("from", "Kỳ từ ngày", true, "dd/MM/yyyy", "01/10/2026", "tu ngay", "ky tu"),
            new("to", "Kỳ đến ngày", true, "dd/MM/yyyy, không trước ngày bắt đầu", "31/10/2026", "den ngay", "ky den"),
            new("title", "Tiêu đề", true, "Tối đa 200 ký tự", "Nghiệm thu dịch vụ tháng 10/2026", "tieu de"),
            new("milestone", "Đợt thanh toán", false, "Tên đợt thanh toán của hợp đồng mà biên bản dùng làm căn cứ", "Đợt 2", "dot", "dot thanh toan"),
            new("status", "Trạng thái", false, "Đã xác nhận (mặc định) / Nháp; phải giống nhau ở mọi dòng của biên bản", "Đã xác nhận", "tinh trang"),
            new("desc", "Mô tả hạng mục", true, "Dòng nghiệm thu, tối đa 300 ký tự", "Bảo trì hệ thống mạng", "mo ta", "hang muc"),
            new("unit", "Đơn vị tính", false, "", "Tháng", "dvt", "don vi"),
            new("qty", "Số lượng", true, "Số dương", "1", "so luong", "sl"),
            new("price", "Đơn giá", true, "Số không âm", "12000000", "don gia", "gia"),
            new("accepted", "Đạt yêu cầu", false, "Có (mặc định) / Không – dòng không đạt không tính vào giá trị nghiệm thu", "Có", "dat", "dat yeu cau"),
            new("note", "Ghi chú", false, "Tối đa 300 ký tự", "", "ghi chu"),
        },
        _ => Array.Empty<ImportColumn>()
    };

    public static string KindTitle(ImportKind k) => k switch { ImportKind.Vendors => "Nhà cung cấp", ImportKind.Items => "Hàng hóa / dịch vụ", ImportKind.Budgets => "Ngân sách năm", ImportKind.Contracts => "Hợp đồng đang thực hiện", ImportKind.Pos => "Đơn mua hàng đang mở", ImportKind.Stock => "Tồn kho đầu kỳ", ImportKind.Milestones => "Mốc thanh toán hợp đồng", ImportKind.Guarantees => "Bảo lãnh hợp đồng", ImportKind.Clauses => "Điều khoản hợp đồng (gồm điều khoản phạt)", ImportKind.PriceFormula => "Công thức điều chỉnh giá", ImportKind.PriceAdjustments => "Kỳ điều chỉnh giá", ImportKind.Obligations => "Nghĩa vụ hợp đồng", ImportKind.Kpis => "Chỉ tiêu KPI / SLA hợp đồng", ImportKind.KpiReadings => "Kết quả đo KPI", ImportKind.ServiceEntries => "Biên bản nghiệm thu dịch vụ", _ => "" };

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

    /// <summary>Đọc ngày: dd/MM/yyyy, d/M/yyyy, yyyy-MM-dd, dd-MM-yyyy, dd.MM.yyyy hoặc số serial của Excel (1–80000); null nếu không đọc được</summary>
    public static DateTime? ParseDate(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        if (t.Length >= 10 && t[4] == '-' && t.Length > 10 && (t[10] == 'T' || t[10] == ' ')) t = t[..10];
        string[] fmts = { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy", "d-M-yyyy", "dd.MM.yyyy", "d.M.yyyy" };
        if (DateTime.TryParseExact(t, fmts, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d.Date;
        if (decimal.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial) && serial >= 1 && serial < 80000)
            return new DateTime(1899, 12, 30).AddDays((double)Math.Floor(serial));
        return null;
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
                Len(r, "code", "Mã hàng", 30); Len(r, "name", "Tên hàng", 200); Len(r, "unit", "Đơn vị tính", 30); Len(r, "spec", "Quy cách", 1000); Len(r, "origin", "Xuất xứ", 100); Len(r, "brand", "Thương hiệu", 100); Len(r, "barcode", "Mã vạch", 50);
                // Excel tự đổi mã dài thành dạng 8.93E+12 và mất chữ số – không nhận
                if (System.Text.RegularExpressions.Regex.IsMatch(r.Get("barcode"), @"^\d+([.,]\d+)?[Ee]\+\d+$")) r.Errors.Add("Mã vạch bị Excel đổi sang dạng số mũ – định dạng ô là Văn bản rồi nhập lại");
                if (r.Get("price").Length > 0) { var p = ParseNumber(r.Get("price")); if (p == null || p < 0 || p > 100_000_000_000m) r.Errors.Add("Giá tham khảo phải là số từ 0 đến 100 tỷ"); }
                if (r.Get("inspect").Length > 0 && ParseYesNo(r.Get("inspect")) == null) r.Errors.Add("«Kiểm tra chất lượng» chỉ nhận Có / Không");
                break;
            case ImportKind.Contracts:
                Len(r, "number", "Số hợp đồng", 30); Len(r, "title", "Tên hợp đồng", 200); Len(r, "terms", "Điều khoản thanh toán", 200);
                CheckTax(r);
                if (r.Get("value").Length > 0) { var v = ParseNumber(r.Get("value")); if (v == null || v < 0 || v > 1_000_000_000_000m) r.Errors.Add("Giá trị hợp đồng phải là số không âm, tối đa 1.000 tỷ"); }
                CheckPercent(r, "vat", "VAT");
                DateTime? signed = CheckDate(r, "signed", "Ngày ký"), start = CheckDate(r, "start", "Hiệu lực từ"), end = CheckDate(r, "end", "Hiệu lực đến");
                start ??= signed;
                if (start != null && end != null && end < start) r.Errors.Add("Hiệu lực đến không được trước ngày bắt đầu");
                if (r.Get("framework").Length > 0 && ParseYesNo(r.Get("framework")) == null) r.Errors.Add("«Hợp đồng khung» chỉ nhận Có / Không");
                if (r.Get("status").Length > 0 && ContractStatusOf(r.Get("status")) == null) r.Errors.Add("Trạng thái chỉ nhận «Đang hiệu lực», «Đã hoàn thành», «Chấm dứt» hoặc «Đã thanh lý»");
                CheckPercent(r, "retention", "Giữ lại mỗi đợt"); CheckPercent(r, "retcap", "Giữ lại tối đa");
                if (r.Get("penalty").Length > 0) { var pn = ParseNumber(r.Get("penalty")); if (pn == null || pn < 0 || pn > 5) r.Errors.Add("Phạt chậm giao phải là số từ 0 đến 5 (%/ngày)"); }
                CheckPercent(r, "pencap", "Mức phạt tối đa"); CheckPercent(r, "advstart", "Bắt đầu thu hồi tạm ứng"); CheckPercent(r, "advend", "Thu hồi hết tạm ứng");
                if (ParseNumber(r.Get("advstart")) is decimal a0 && ParseNumber(r.Get("advend")) is decimal a1 && a1 < a0) r.Errors.Add("Thu hồi hết tạm ứng không được nhỏ hơn mức bắt đầu");
                if (r.Get("secamount").Length > 0) { var sa = ParseNumber(r.Get("secamount")); if (sa == null || sa < 0 || sa > 1_000_000_000_000m) r.Errors.Add("Bảo đảm thực hiện phải là số không âm"); }
                Len(r, "secref", "Số bảo lãnh", 100); CheckDate(r, "secexpiry", "Bảo lãnh hiệu lực đến"); CheckDate(r, "warranty", "Hết hạn bảo hành");
                if (ParseNumber(r.Get("secamount")) > 0 && r.Get("secexpiry").Length == 0) r.Warnings.Add("Có số tiền bảo lãnh nhưng chưa có ngày hiệu lực – hệ thống sẽ không cảnh báo hết hạn bảo lãnh");
                break;
            case ImportKind.Pos:
                Len(r, "number", "Số PO", 30); Len(r, "desc", "Diễn giải", 300); Len(r, "unit", "Đơn vị tính", 30); Len(r, "terms", "Điều khoản thanh toán", 200); Len(r, "note", "Ghi chú", 500);
                CheckTax(r); CheckPercent(r, "vat", "VAT");
                var od = CheckDate(r, "orderdate", "Ngày đặt"); var dd = CheckDate(r, "deliverydate", "Ngày giao");
                if (od != null && dd != null && dd < od) r.Errors.Add("Ngày giao không được trước ngày đặt");
                var qty = r.Get("qty").Length > 0 ? ParseNumber(r.Get("qty")) : null;
                if (r.Get("qty").Length > 0 && (qty == null || qty <= 0 || qty > 1_000_000_000m)) r.Errors.Add("Số lượng đặt phải là số dương");
                if (r.Get("price").Length > 0) { var p = ParseNumber(r.Get("price")); if (p == null || p < 0 || p > 100_000_000_000m) r.Errors.Add("Đơn giá phải là số từ 0 đến 100 tỷ"); }
                if (r.Get("received").Length > 0) { var rc = ParseNumber(r.Get("received")); if (rc == null || rc < 0) r.Errors.Add("Số lượng đã nhận phải là số không âm"); else if (qty != null && rc > qty) r.Errors.Add("Số lượng đã nhận vượt số lượng đặt"); }
                break;
            case ImportKind.Milestones:
                Len(r, "contract", "Số hợp đồng", 30); Len(r, "name", "Tên đợt", 200); Len(r, "condition", "Điều kiện thanh toán", 500);
                if (r.Get("type").Length > 0 && MilestoneTypeOf(r.Get("type")) == null) r.Errors.Add("Loại chỉ nhận «Đợt thanh toán» hoặc «Tạm ứng»");
                if (r.Get("percent").Length > 0) { var pc = ParseNumber(r.Get("percent")); if (pc == null || pc <= 0 || pc > 100) r.Errors.Add("Tỷ lệ phải lớn hơn 0 và không quá 100"); }
                CheckDate(r, "due", "Dự kiến");
                break;
            case ImportKind.Guarantees:
                Len(r, "contract", "Số hợp đồng", 30); Len(r, "ref", "Số bảo lãnh", 100); Len(r, "bank", "Ngân hàng", 100); Len(r, "note", "Ghi chú", 500);
                if (r.Get("type").Length > 0 && GuaranteeTypeOf(r.Get("type")) == null) r.Errors.Add("Loại bảo lãnh chỉ nhận «Bảo lãnh tạm ứng», «Bảo lãnh bảo hành» hoặc «Bảo lãnh thực hiện»");
                if (r.Get("amount").Length > 0) { var ga = ParseNumber(r.Get("amount")); if (ga == null || ga <= 0 || ga > 1_000_000_000_000m) r.Errors.Add("Giá trị bảo lãnh phải là số lớn hơn 0"); }
                CheckDate(r, "expiry", "Hiệu lực đến"); CheckDate(r, "released", "Đã giải tỏa ngày");
                break;
            case ImportKind.Clauses:
                Len(r, "contract", "Số hợp đồng", 30); Len(r, "title", "Tiêu đề điều khoản", 200); Len(r, "text", "Nội dung", 4000);
                break;
            case ImportKind.PriceFormula:
                Len(r, "contract", "Số hợp đồng", 30); Len(r, "name", "Thành phần", 100);
                if (r.Get("weight").Length > 0) { var w = ParseNumber(r.Get("weight")); if (w == null || w <= 0 || w > 1) r.Errors.Add("Tỷ trọng phải lớn hơn 0 và không quá 1 (0,4 = 40%)"); }
                if (r.Get("base").Length > 0) { var b = ParseNumber(r.Get("base")); if (b == null || b <= 0 || b > 1_000_000_000m) r.Errors.Add("Chỉ số gốc phải lớn hơn 0"); }
                break;
            case ImportKind.PriceAdjustments:
                Len(r, "contract", "Số hợp đồng", 30); Len(r, "period", "Kỳ điều chỉnh", 100); Len(r, "note", "Ghi chú", 1000);
                if (r.Get("base").Length > 0) { var ba = ParseNumber(r.Get("base")); if (ba == null || ba <= 0 || ba > 1_000_000_000_000m) r.Errors.Add("Giá trị kỳ phải là số lớn hơn 0"); }
                if (r.Get("indices").Length > 0 && ParseIndices(r.Get("indices")).Error is string ie) r.Errors.Add(ie);
                if (r.Get("status").Length > 0 && AdjustmentStatusOf(r.Get("status")) == null) r.Errors.Add("Trạng thái chỉ nhận «Chờ duyệt» hoặc «Đã duyệt»");
                break;
            case ImportKind.Obligations:
                Len(r, "contract", "Số hợp đồng", 30); Len(r, "title", "Nghĩa vụ", 250); Len(r, "owner", "Người phụ trách", 50); Len(r, "note", "Ghi chú", 500);
                if (r.Get("party").Length > 0 && ObligationPartyOf(r.Get("party")) == null) r.Errors.Add("Bên thực hiện chỉ nhận «Nhà cung cấp» hoặc «Bên mua»");
                CheckDate(r, "due", "Hạn"); var cd = CheckDate(r, "completed", "Ngày hoàn thành");
                if (r.Get("repeat").Length > 0) { var rp = ParseNumber(r.Get("repeat")); if (rp == null || rp != Math.Floor(rp.Value) || rp < 0 || rp > 60) r.Errors.Add("Lặp lại phải là số nguyên 0–60 tháng"); }
                var st = r.Get("status").Length == 0 ? 1 : ObligationStatusOf(r.Get("status"));
                if (st == null) r.Errors.Add("Trạng thái chỉ nhận «Đang chờ», «Đã hoàn thành» hoặc «Miễn – hủy»");
                if (st == 3 && r.Get("note").Length == 0) r.Errors.Add("Nghĩa vụ miễn / hủy phải có ghi chú lý do");
                if (st == 1 && cd != null) r.Warnings.Add("Có ngày hoàn thành nhưng trạng thái «Đang chờ» – ngày hoàn thành bị bỏ qua");
                break;
            case ImportKind.Kpis:
                Len(r, "contract", "Số hợp đồng", 30); Len(r, "name", "Chỉ tiêu", 200); Len(r, "unit", "Đơn vị", 30);
                if (r.Get("target").Length > 0 && ParseNumber(r.Get("target")) == null) r.Errors.Add("Mục tiêu phải là số");
                if (r.Get("higher").Length > 0 && ParseYesNo(r.Get("higher")) == null) r.Errors.Add("«Càng cao càng tốt» chỉ nhận Có / Không");
                if (r.Get("penalty").Length > 0) { var pp = ParseNumber(r.Get("penalty")); if (pp == null || pp < 0 || pp > 100) r.Errors.Add("Phạt mỗi kỳ không đạt phải là số từ 0 đến 100"); }
                break;
            case ImportKind.KpiReadings:
                Len(r, "contract", "Số hợp đồng", 30); Len(r, "kpi", "Chỉ tiêu", 200); Len(r, "period", "Kỳ đo", 50); Len(r, "note", "Ghi chú", 500);
                if (r.Get("value").Length > 0 && ParseNumber(r.Get("value")) == null) r.Errors.Add("Kết quả phải là số");
                break;
            case ImportKind.ServiceEntries:
                Len(r, "number", "Số biên bản", 30); Len(r, "contract", "Số hợp đồng", 30); Len(r, "title", "Tiêu đề", 200); Len(r, "desc", "Mô tả hạng mục", 300); Len(r, "unit", "Đơn vị tính", 30); Len(r, "note", "Ghi chú", 300);
                var pf = CheckDate(r, "from", "Kỳ từ ngày"); var pt = CheckDate(r, "to", "Kỳ đến ngày");
                if (pf != null && pt != null && pt < pf) r.Errors.Add("Kỳ đến ngày không được trước kỳ từ ngày");
                if (r.Get("status").Length > 0 && ServiceEntryStatusOf(r.Get("status")) == null) r.Errors.Add("Trạng thái chỉ nhận «Đã xác nhận» hoặc «Nháp»");
                var sq = r.Get("qty").Length > 0 ? ParseNumber(r.Get("qty")) : null;
                if (r.Get("qty").Length > 0 && (sq == null || sq <= 0 || sq > 1_000_000_000m)) r.Errors.Add("Số lượng phải là số dương");
                if (r.Get("price").Length > 0) { var sp = ParseNumber(r.Get("price")); if (sp == null || sp < 0 || sp > 100_000_000_000m) r.Errors.Add("Đơn giá phải là số từ 0 đến 100 tỷ"); }
                if (r.Get("accepted").Length > 0 && ParseYesNo(r.Get("accepted")) == null) r.Errors.Add("«Đạt yêu cầu» chỉ nhận Có / Không");
                break;
            case ImportKind.Stock:
                Len(r, "note", "Ghi chú", 300);
                if (r.Get("opening").Length > 0) { var o = ParseNumber(r.Get("opening")); if (o == null || o < 0 || o > 1_000_000_000m) r.Errors.Add("Tồn đầu kỳ phải là số không âm"); }
                foreach (var (k, label) in new[] { ("reorder", "Điểm đặt hàng lại"), ("safety", "Tồn an toàn"), ("reorderqty", "Số lượng đặt mỗi lần") })
                    if (r.Get(k).Length > 0) { var x = ParseNumber(r.Get(k)); if (x == null || x < 0 || x > 1_000_000_000m) r.Errors.Add(label + " phải là số không âm"); }
                CheckDate(r, "trackfrom", "Theo dõi từ ngày");
                if (r.Get("lead").Length > 0) { var l = ParseNumber(r.Get("lead")); if (l == null || l != Math.Floor(l.Value) || l < 0 || l > 365) r.Errors.Add("Thời gian giao hàng phải là số nguyên 0–365"); }
                break;
            case ImportKind.Budgets:
                if (r.Get("year").Length > 0) { var y = ParseNumber(r.Get("year")); if (y == null || y != Math.Floor(y.Value) || y < 2000 || y > 2100) r.Errors.Add("Năm phải là số nguyên từ 2000 đến 2100"); }
                if (r.Get("amount").Length > 0) { var a = ParseNumber(r.Get("amount")); if (a == null || a < 0 || a > 1_000_000_000_000m) r.Errors.Add("Ngân sách phải là số không âm, tối đa 1.000 tỷ"); }
                Len(r, "dept", "Phòng ban", 100); Len(r, "note", "Ghi chú", 500);
                break;
        }
    }

    private static void CheckTax(ImportRow r)
    {
        if (r.Get("tax").Length == 0) return;
        var fixedTax = FixTaxCode(r.Get("tax"), out var padded);
        if (!TaxCode.FormatOk(fixedTax)) r.Errors.Add("Mã số thuế phải gồm 10 số (hoặc 13 số cho đơn vị phụ thuộc)");
        else { r.V["tax"] = fixedTax; if (padded) r.Warnings.Add("Mã số thuế thiếu số 0 đầu (Excel đã bỏ) – đã tự bù"); }
    }

    private static void CheckPercent(ImportRow r, string key, string label)
    {
        if (r.Get(key).Length == 0) return;
        var p = ParseNumber(r.Get(key));
        if (p == null || p < 0 || p > 100) r.Errors.Add(label + " phải là số từ 0 đến 100");
    }

    private static DateTime? CheckDate(ImportRow r, string key, string label)
    {
        if (r.Get(key).Length == 0) return null;
        var d = ParseDate(r.Get(key));
        if (d == null || d.Value.Year < 2000 || d.Value.Year > 2100) { r.Errors.Add($"«{label}» không phải ngày hợp lệ (dd/MM/yyyy)"); return null; }
        return d;
    }

    /// <summary>Loại bảo lãnh: 1 = tạm ứng, 2 = bảo hành, 3 = thực hiện; null nếu không nhận ra</summary>
    public static int? GuaranteeTypeOf(string? s) => Norm(s) switch
    {
        "bao lanh tam ung" or "tam ung" or "advance" => 1, "bao lanh bao hanh" or "bao hanh" or "warranty" => 2,
        "bao lanh thuc hien" or "thuc hien" or "performance" or "bao lanh thuc hien bo sung" => 3, _ => null
    };

    /// <summary>Trạng thái kỳ điều chỉnh giá: 1 = chờ duyệt (mặc định), 2 = đã duyệt; null nếu không nhận ra</summary>
    public static int? AdjustmentStatusOf(string? s) => Norm(s) switch { "" or "cho duyet" or "pending" => 1, "da duyet" or "approved" => 2, _ => null };

    /// <summary>Đọc «Tên=giá trị; Tên=giá trị» (phân cách bằng ; hoặc xuống dòng); khóa là tên đã chuẩn hóa (không dấu, chữ thường)</summary>
    public static (Dictionary<string, decimal> Values, string? Error) ParseIndices(string? s)
    {
        var d = new Dictionary<string, decimal>();
        foreach (var part in (s ?? "").Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var i = part.IndexOf('=');
            if (i <= 0 || i == part.Length - 1) return (d, $"Chỉ số kỳ sai dạng ở «{(part.Length > 30 ? part[..30] + "…" : part)}» – dùng Tên=giá trị");
            var key = Norm(part[..i]); var v = ParseNumber(part[(i + 1)..]);
            if (key.Length == 0) return (d, "Chỉ số kỳ có thành phần không tên");
            if (v == null || v <= 0) return (d, $"Chỉ số «{part[..i].Trim()}» phải là số lớn hơn 0");
            if (!d.TryAdd(key, v.Value)) return (d, $"Thành phần «{part[..i].Trim()}» bị lặp trong chỉ số kỳ");
        }
        return d.Count == 0 && !string.IsNullOrWhiteSpace(s) ? (d, "Chỉ số kỳ trống") : (d, null);
    }

    /// <summary>Bên thực hiện nghĩa vụ: 1 = Bên mua, 2 = Nhà cung cấp (mặc định); null nếu không nhận ra</summary>
    public static int? ObligationPartyOf(string? s) => Norm(s) switch { "" or "nha cung cap" or "ncc" or "vendor" => 2, "ben mua" or "buyer" => 1, _ => null };
    /// <summary>Trạng thái nghĩa vụ: 1 = Đang chờ, 2 = Đã hoàn thành, 3 = Miễn / hủy; null nếu không nhận ra</summary>
    public static int? ObligationStatusOf(string? s) => Norm(s) switch { "" or "dang cho" or "open" => 1, "da hoan thanh" or "hoan thanh" or "done" => 2, "mien huy" or "mien" or "huy" or "mien / huy" or "waived" => 3, _ => null };
    /// <summary>Trạng thái biên bản nghiệm thu: 2 = Đã xác nhận (mặc định), 1 = Nháp; null nếu không nhận ra</summary>
    public static int? ServiceEntryStatusOf(string? s) => Norm(s) switch { "" or "da xac nhan" or "xac nhan" or "confirmed" => 2, "nhap" or "draft" => 1, _ => null };

    /// <summary>Loại đợt: 1 = Tạm ứng, 3 = Đợt thanh toán (mặc định); null nếu không nhận ra</summary>
    public static int? MilestoneTypeOf(string? s) => Norm(s) switch { "" or "dot thanh toan" or "dot" or "milestone" => 3, "tam ung" or "advance" => 1, _ => null };

    /// <summary>Trạng thái hợp đồng nhận khi nhập: Đang hiệu lực (1) hoặc Đã hoàn thành (2); null nếu không nhận ra</summary>
    public static int? ContractStatusOf(string? s) => Norm(s) switch { "" or "dang hieu luc" or "hieu luc" or "active" => 1, "da hoan thanh" or "hoan thanh" or "completed" => 2, "cham dut" or "terminated" => 3, "da thanh ly" or "thanh ly" or "liquidated" => 4, _ => null };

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
        ImportKind.Contracts => r.Get("number").Length > 0 ? r.Get("number").ToUpperInvariant() : null,
        ImportKind.Stock => r.Get("item").Length > 0 ? r.Get("item").ToUpperInvariant() : null,
        ImportKind.Milestones => r.Get("contract").Length > 0 && r.Get("name").Length > 0 ? r.Get("contract").ToUpperInvariant() + "|" + Norm(r.Get("name")) : null,
        ImportKind.Guarantees => r.Get("contract").Length > 0 ? r.Get("contract").ToUpperInvariant() + "|" + GuaranteeTypeOf(r.Get("type")) + "|" + (r.Get("ref").Length > 0 ? Norm(r.Get("ref")) : r.Get("amount") + "|" + r.Get("expiry")) : null,
        ImportKind.Clauses => r.Get("contract").Length > 0 && r.Get("title").Length > 0 ? r.Get("contract").ToUpperInvariant() + "|" + Norm(r.Get("title")) : null,
        ImportKind.PriceFormula => r.Get("contract").Length > 0 && r.Get("name").Length > 0 ? r.Get("contract").ToUpperInvariant() + "|" + Norm(r.Get("name")) : null,
        ImportKind.PriceAdjustments => r.Get("contract").Length > 0 && r.Get("period").Length > 0 ? r.Get("contract").ToUpperInvariant() + "|" + Norm(r.Get("period")) : null,
        ImportKind.Obligations => r.Get("contract").Length > 0 && r.Get("title").Length > 0 ? r.Get("contract").ToUpperInvariant() + "|" + Norm(r.Get("title")) + "|" + r.Get("due") : null,
        ImportKind.Kpis => r.Get("contract").Length > 0 && r.Get("name").Length > 0 ? r.Get("contract").ToUpperInvariant() + "|" + Norm(r.Get("name")) : null,
        ImportKind.KpiReadings => r.Get("contract").Length > 0 && r.Get("kpi").Length > 0 && r.Get("period").Length > 0 ? r.Get("contract").ToUpperInvariant() + "|" + Norm(r.Get("kpi")) + "|" + Norm(r.Get("period")) : null,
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
        if (kind == ImportKind.Items)
        {
            var barcodes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows.Where(x => x.Get("barcode").Length > 0))
                if (barcodes.TryGetValue(r.Get("barcode"), out var first)) r.Errors.Add($"Mã vạch trùng với dòng {first} trong cùng file");
                else barcodes[r.Get("barcode")] = r.Line;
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
