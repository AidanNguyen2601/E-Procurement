namespace EProcurement.Web.Infrastructure;

/// <summary>Chương hướng dẫn dòng tiền / chiết khấu thanh toán sớm, ma trận Kraljic và mẫu RFx</summary>
public static partial class GuideContent
{
    private static GuideChapter StrategyTools() => new("cash-kraljic-rfx", "Dòng tiền, Kraljic và mẫu RFx", "wallet",
        "Dự báo chi tiền và cơ hội chiết khấu thanh toán sớm, phân loại nhóm hàng theo ma trận Kraljic, thư viện mẫu RFI / RFQ / RFP.",
        new[]
        {
            new GuideSection("cashflow", "Dòng tiền chi và chiết khấu thanh toán sớm", "Kế toán, Giám đốc",
                "Xem tiền sắp phải chi theo tuần và hóa đơn nào nên trả sớm để hưởng chiết khấu.",
                new[]
                {
                    "Ở form **nhà cung cấp** (kế toán), nhập **Chiết khấu thanh toán sớm (%)** và **số ngày hưởng** – ví dụ 2% nếu trả trong 10 ngày (điều khoản \"2/10 net 30\"). Trên từng hóa đơn có thể đặt điều khoản riêng ở khung **Chiết khấu thanh toán sớm**.",
                    "Mở **Báo cáo → Dòng tiền chi & chiết khấu sớm**: bảng dự báo theo tuần gồm hóa đơn chưa trả theo hạn, đề nghị thanh toán chưa chi và đợt thanh toán hợp đồng chưa đề nghị.",
                    "Bảng **Cơ hội hưởng chiết khấu** cho mỗi hóa đơn: hạn hưởng, số tiền tiết kiệm, **lợi suất quy năm** và khuyến nghị. Danh sách xếp nhóm **Nên trả sớm** lên đầu theo số tiền tiết kiệm.",
                    "Khi lập **đề nghị thanh toán** cho hóa đơn còn trong hạn hưởng, ô **Hưởng chiết khấu thanh toán sớm** (mặc định chọn) trừ chiết khấu vào số thực chi. Đề nghị phải được **ghi nhận chi trước hạn hưởng**; quá hạn thì hệ thống chặn chi, kế toán chọn **Bỏ chiết khấu** (thực chi trở về đủ số; nếu đã duyệt thì phải trình duyệt lại).",
                    "Bảng **Đề nghị đang hưởng chiết khấu** nhắc hạn chi; thẻ đầu trang cho thấy chiết khấu **đã hưởng** và **đã bỏ lỡ** (hóa đơn trả sau hạn hưởng) trong 180 ngày gần nhất.",
                },
                new[]
                {
                    "Lợi suất năm = d/(1−d) × 365/(hạn thường − hạn hưởng), ví dụ 2/10 net 30 ≈ 37,2%. Khuyến nghị **Nên trả sớm** khi lợi suất cao hơn **chi phí vốn năm** (mặc định 10%, Quản trị chỉnh ở Thiết lập → Quy trình duyệt & nghiệm thu).",
                    "Chiết khấu tính trên số tiền đề nghị thanh toán của hóa đơn (không vượt số thực chi). Thuế khấu trừ (nhà thầu nước ngoài / TNCN) vẫn tính trên số tiền đề nghị, không trừ chiết khấu trước. Chiết khấu giảm số tiền chi ra; hạch toán thu nhập tài chính do kế toán thực hiện ngoài hệ thống.",
                    "Dự báo là ước tính: đề nghị thanh toán chưa duyệt được tính sau 7 ngày kể từ ngày đề nghị, đã duyệt tính ngay hôm nay.",
                },
                new[] { new GuideShot("cashflow", "Dự báo dòng tiền chi và cơ hội chiết khấu"), new GuideShot("invoice-discount", "Điều khoản chiết khấu trên hóa đơn"), new GuideShot("payment-discount", "Đề nghị thanh toán đã trừ chiết khấu và hạn chi") }, "/CashFlow", "Mở Dòng tiền chi"),
            new GuideSection("kraljic", "Ma trận Kraljic", "Mua hàng, Giám đốc, Kế toán",
                "Phân loại nhóm hàng thành Chiến lược, Đòn bẩy, Nút thắt, Thường quy để chọn chiến lược mua phù hợp.",
                new[]
                {
                    "Mở **Báo cáo → Ma trận Kraljic nhóm hàng**, chọn khoảng ngày (mặc định từ đầu năm).",
                    "Mỗi nhóm hàng được xếp vào ô theo **tác động chi tiêu** (thuộc nhóm A của Pareto hoặc chiếm từ 10% tổng chi tiêu) và **rủi ro nguồn cung** (từ 50 điểm là cao). Mỗi ô kèm gợi ý chiến lược mua.",
                    "Bảng bên dưới cho từng nhóm: chi tiêu, tỷ trọng, hạng ABC, số nhà cung cấp, mức phụ thuộc nhà cung cấp lớn nhất, điểm rủi ro.",
                    "Người mua bấm chọn ô khác, nhập **lý do** rồi **Lưu** để điều chỉnh; dấu ✎ cho biết nhóm đã điều chỉnh. **Bỏ điều chỉnh** để quay về kết quả tự tính.",
                },
                new[]
                {
                    "Điểm rủi ro = 40% khan hiếm nhà cung cấp (1 NCC = 100, 2 = 70, 3 = 40, 4 = 20, từ 5 = 0) + 35% tỷ trọng của NCC lớn nhất + 25% điểm rủi ro trung bình của NCC (tính theo chi tiêu). Nhóm chưa có điểm rủi ro NCC (dấu *) chia lại trọng số.",
                    "Chỉ là phân loại gợi ý từ dữ liệu mua hàng đã có; các yếu tố ngoài hệ thống (độ khan hiếm thị trường, rủi ro địa chính trị…) do người mua điều chỉnh.",
                },
                new[] { new GuideShot("kraljic", "Ma trận Kraljic và bảng phân loại nhóm hàng") }, "/Kraljic", "Mở ma trận Kraljic"),
            new GuideSection("rfx", "Mẫu RFx (RFI / RFQ / RFP)", "Mua hàng tạo mẫu; Giám đốc, Người duyệt xem",
                "Tạo một lần bộ câu hỏi chuẩn rồi chèn vào yêu cầu của RFQ hoặc gói thầu thay vì soạn lại.",
                new[]
                {
                    "Mở **Danh mục → Mẫu RFx (RFI / RFQ / RFP)**, bấm **Thêm mẫu có sẵn** để có 3 mẫu khởi đầu hoặc **Tạo mẫu**.",
                    "Mỗi mẫu có loại (RFI thu thập thông tin, RFQ báo giá, RFP đề xuất), nhóm hàng tùy chọn, điều kiện chung và danh sách câu hỏi theo từng phần: kiểu trả lời (văn bản, số, có / không, tệp), bắt buộc hay không và trọng số. Bấm **Nhân bản** để làm mẫu mới từ mẫu cũ.",
                    "Ở form **tạo RFQ** và **tạo gói thầu**, dùng ô **Chèn từ mẫu RFx…** cạnh nhãn yêu cầu: nội dung đã đánh số theo phần được chèn vào ô, sửa tiếp được.",
                },
                new[]
                {
                    "Chỉ mẫu RFP dùng trọng số; các trọng số khác 0 phải cộng đúng 100.",
                    "Mẫu chèn dưới dạng văn bản vào ô yêu cầu; hệ thống chưa tạo biểu mẫu trả lời trực tuyến riêng cho nhà cung cấp theo từng câu hỏi.",
                },
                new[] { new GuideShot("rfx-templates", "Thư viện mẫu RFx"), new GuideShot("rfx-details", "Chi tiết mẫu và nội dung sẽ chèn") }, "/RfxTemplates", "Mở mẫu RFx"),
        });
}
