namespace EProcurement.Web.Infrastructure;

/// <summary>Chương hướng dẫn kế toán cuối kỳ: GRNI, chuyển ngân sách và cam kết, khấu trừ thuế khi thanh toán</summary>
public static partial class GuideContent
{
    private static GuideChapter FinanceClose() => new("finance-close", "Kế toán cuối kỳ: GRNI, ngân sách, khấu trừ thuế", "coins",
        "Dự phòng chi phí hàng đã nhận chưa có hóa đơn, chuyển ngân sách có duyệt kèm cam kết hợp đồng, và khấu trừ thuế nhà thầu nước ngoài / TNCN khi thanh toán.",
        new[]
        {
            new GuideSection("grni", "Hàng đã nhận chưa có hóa đơn (GRNI)", "Kế toán; Giám đốc xem",
                "Báo cáo dự phòng chi phí cuối kỳ: hàng đã nhận đạt nhưng nhà cung cấp chưa xuất hóa đơn, kèm tuổi nợ.",
                new[]
                {
                    "Mở **Báo cáo → Hàng nhận chưa có hóa đơn (GRNI)**.",
                    "Chọn **ngày chốt** (cuối kỳ) và nhà cung cấp nếu cần, bấm **Xem**.",
                    "Mỗi dòng PO hiển thị đã nhận, đã trả, đã có hóa đơn, số chưa có hóa đơn, giá trị dự phòng và tuổi nợ theo các khoảng 0–30, 31–60, 61–90, trên 90 ngày. Dùng nút **Xuất Excel** của bảng để gửi kế toán tổng hợp.",
                },
                new[]
                {
                    "Số chưa có hóa đơn = nhận đạt − hàng trả đã xác nhận − số đã có hóa đơn (hóa đơn bị từ chối không tính), tính đến ngày chốt.",
                    "Hóa đơn được coi là trừ vào các lần nhận cũ trước, nên tuổi nợ tính theo các lần nhận mới nhất.",
                    "Giá trị trước VAT; cột VAT ước tính cho biết thuế đầu vào dự kiến.",
                },
                new[] { new GuideShot("grni", "Báo cáo GRNI: dự phòng và tuổi nợ theo khoảng ngày") }, "/Grni", "Mở GRNI"),
            new GuideSection("budget-transfer", "Chuyển ngân sách và cam kết hợp đồng", "Nhân viên mua hàng, Giám đốc, Quản trị",
                "Điều chỉnh ngân sách giữa hai dòng cùng năm có duyệt, và xem nghĩa vụ thanh toán hợp đồng chưa chi trong năm.",
                new[]
                {
                    "Mở **Ngân sách → Chuyển ngân sách**, chọn dòng nguồn (hiển thị phần còn lại), dòng nhận, số tiền trước VAT và lý do, bấm **Gửi**.",
                    "Giám đốc hoặc Quản trị **khác người đề nghị** bấm **Duyệt** (hoặc **Từ chối** kèm lý do). Khi duyệt, ngân sách dòng nguồn giảm và dòng nhận tăng đúng số tiền.",
                    "Cột **Cam kết HĐ (dự báo)** ở bảng ngân sách là các đợt thanh toán chưa chi trong năm của hợp đồng đang hiệu lực; số **còn** bên dưới là ngân sách còn lại sau cam kết.",
                },
                new[]
                {
                    "Chỉ chuyển giữa các dòng cùng năm; số tiền không vượt phần còn lại của dòng nguồn (đã trừ các đề nghị chuyển đang chờ).",
                    "Cam kết thay cho phần giữ chỗ khi lớn hơn, không cộng trùng; đợt đã có đề nghị thanh toán (không bị từ chối) không còn là cam kết.",
                    "Cam kết gắn vào dòng \"tất cả nhóm hàng\" của phòng ban của PR trong gói thầu; hợp đồng không có gói thầu không được tính.",
                },
                new[] { new GuideShot("budget-transfers", "Đề nghị chuyển ngân sách và duyệt"), new GuideShot("budgets-commit", "Bảng ngân sách với cột cam kết hợp đồng") }, "/Budgets/Transfers", "Mở Chuyển ngân sách"),
            new GuideSection("withholding", "Khấu trừ thuế nhà thầu nước ngoài và TNCN", "Kế toán, Quản trị cấu hình; Giám đốc duyệt",
                "Tự tính thuế khấu trừ khi duyệt đề nghị thanh toán cho nhà cung cấp là nhà thầu nước ngoài hoặc cá nhân, và trừ vào số thực chi.",
                new[]
                {
                    "Ở form nhà cung cấp (chỉ kế toán / quản trị thấy), chọn **Diện thuế khi thanh toán** và, với nhà thầu nước ngoài, **loại hoạt động**.",
                    "Mở **Hợp đồng & thanh toán → Khấu trừ thuế** để xác nhận tỷ lệ GTGT, TNDN / TNCN, ngưỡng và tài khoản hạch toán rồi bấm **Lưu**.",
                    "Đề nghị thanh toán đang chờ duyệt hiển thị dòng **Sẽ khấu trừ khi duyệt**. Khi Giám đốc duyệt, thuế được ghi vào đề nghị và trừ khỏi số thực chi; file ngân hàng và API dùng số thực chi này.",
                },
                new[]
                {
                    "**Tỷ lệ mặc định chỉ để tham khảo** – kế toán thuế phải xác nhận theo quy định hiện hành và hợp đồng trước khi dùng thật.",
                    "Thuế tính trên số tiền đề nghị của đề nghị thanh toán; thay đổi tỷ lệ chỉ áp dụng cho các đề nghị duyệt sau đó.",
                    "TNCN cá nhân cư trú chỉ khấu trừ khi giá trị mỗi lần chi đạt ngưỡng; thuế không vượt số thực chi còn lại.",
                    "API `/api/v1/payments` trả thêm nhóm `withholding` (GTGT, TNDN, TNCN) để ERP hạch toán.",
                },
                new[] { new GuideShot("withholding-rules", "Cấu hình tỷ lệ khấu trừ thuế và tài khoản hạch toán"), new GuideShot("payment-withholding", "Đề nghị thanh toán: dòng Sẽ khấu trừ khi duyệt") }, "/WithholdingRules", "Mở Khấu trừ thuế"),
        });
}
