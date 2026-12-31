namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: tiến độ từng bước chào giá cạnh tranh, trường tùy biến trên danh sách / báo cáo / điện thoại, thiết kế form kéo thả, luồng duyệt đề nghị thanh toán</summary>
    private static Dictionary<string, string> Ext39() => new(StringComparer.Ordinal)
    {
        // các bước quy trình
        ["Các bước quy trình"] = "Process steps", ["Chào giá cạnh tranh"] = "Competitive quotation",
        ["Lập & phát hành hồ sơ chào giá"] = "Prepare & issue the RFQ", ["Nhận báo giá – hết hạn nộp"] = "Receive quotes – submission deadline",
        ["Đánh giá, đề xuất kết quả"] = "Evaluate, propose result", ["Đặt hàng"] = "Place order",
        ["Quá hạn bước (gói thầu, chào giá)"] = "Step overdue (tenders, RFQs)",
        ["Cảnh báo người phụ trách và Giám đốc khi gói thầu / hồ sơ chào giá quá hạn bước hiện tại (theo Thiết lập → Các bước quy trình; nhắc lại mỗi tuần)"] =
            "Warn the person in charge and the Director when a tender / RFQ is past the due date of its current step (per Settings → Process steps; repeated weekly)",
        ["Số ngày từng bước của gói thầu (lập HSMT → ký hợp đồng) và chào giá cạnh tranh (phát hành → đặt hàng), bước tùy chọn, bước bổ sung – dùng để theo dõi tiến độ từng bước"] =
            "Days for each step of tenders (bidding documents → contract signing) and competitive quotations (issue → order), optional and custom steps – used for step-by-step progress",
        ["Hạn mỗi bước = ngày bước trước hoàn thành (chưa xong thì hạn của bước trước) + số ngày dưới đây. Bước có hạn cố định lấy theo dữ liệu chứng từ (thời điểm đóng thầu, hạn nộp báo giá, hạn kiến nghị). Bước hệ thống tự ghi nhận hoàn thành theo dữ liệu chứng từ; bước bổ sung (ví dụ: xin ý kiến pháp chế, họp hội đồng) do người phụ trách đánh dấu hoàn thành."] =
            "Each step is due = completion date of the previous step (its due date if not done) + the days below. Steps with a fixed due date follow the document (bid closing, quote deadline, complaint deadline). System steps are completed automatically from document data; custom steps (e.g. legal review, board meeting) are marked done by the person in charge.",
        ["Hạn mỗi bước = ngày bước trước hoàn thành (chưa xong thì hạn của bước trước) + số ngày cấu hình ở Thiết lập → Các bước quy trình. Bước hệ thống tự ghi nhận hoàn thành theo dữ liệu chứng từ; bước bổ sung do người phụ trách đánh dấu."] =
            "Each step is due = completion date of the previous step (its due date if not done) + the days set in Settings → Process steps. System steps are completed automatically from document data; custom steps are marked by the person in charge.",
        ["Mỗi chấm là một bước: xanh lá = xong đúng hạn, vàng = xong trễ, xanh dương = đang thực hiện, đỏ = quá hạn. Hạn tính theo Thiết lập → Các bước quy trình; người phụ trách có thể đặt hạn riêng cho từng chứng từ."] =
            "Each dot is a step: green = done on time, yellow = done late, blue = in progress, red = overdue. Due dates follow Settings → Process steps; the person in charge can set a due date per document.",
        ["theo dữ liệu chứng từ"] = "from document data", ["Hạn theo dữ liệu chứng từ."] = "Due date comes from the document.",
        ["Hạn của bước này theo dữ liệu chứng từ (thời điểm đóng thầu / hạn nộp báo giá) – sửa chứng từ / gia hạn để đổi."] = "This step's due date comes from the document (bid closing / quote deadline) – edit or extend the document to change it.",
        ["Hạn không được trước ngày lập chứng từ."] = "The due date cannot be before the document was created.", ["Chứng từ đã hủy."] = "The document is cancelled.",
        ["Bước hệ thống tự ghi nhận hoàn thành theo dữ liệu chứng từ."] = "System steps are completed automatically from document data.",
        ["Đã lưu {0} bước ({1} bước bổ sung). Tiến độ được tính lại."] = "Saved {0} steps ({1} custom). Progress is recalculated.",
        ["Tiến độ tất cả"] = "All progress", ["Dự kiến hoàn tất"] = "Expected completion", ["dự kiến hoàn tất"] = "expected completion",
        ["Không có chứng từ phù hợp."] = "No matching documents.", ["Số / tên"] = "Number / title",
        // trường tùy biến: danh sách, thiết kế form
        ["Có chứa…"] = "Contains…", ["Hiện trong danh sách"] = "Show in lists", ["Thành cột trong danh sách, xuất Excel theo bảng"] = "As a list column, exported to Excel with the table",
        ["Độ rộng trên form"] = "Width on form", ["Nhóm trên form"] = "Form group", ["Cả dòng"] = "Full row", ["cả dòng"] = "full row", ["Nhóm / độ rộng"] = "Group / width",
        ["Để trống = Thông tin bổ sung"] = "Empty = Additional information", ["Nhóm (để trống = Thông tin bổ sung)"] = "Group (empty = Additional information)",
        ["Thiết kế form"] = "Form designer", ["Thiết kế form (kéo thả)"] = "Form designer (drag & drop)", ["Các trường"] = "Fields", ["kéo để sắp xếp"] = "drag to reorder",
        ["Xem trước form"] = "Form preview", ["Lưu bố cục"] = "Save layout", ["Đã lưu bố cục form {0}."] = "Saved the {0} form layout.",
        ["Chưa có trường đang dùng cho {0}."] = "No active fields for {0} yet.",
        ["Kéo thả các ô để đổi thứ tự trên form; chọn độ rộng (1/4, 1/3, 1/2, cả dòng), nhóm (tiêu đề nhóm trên form) và có hiện thành cột trong danh sách không. Khung bên phải xem trước bố cục; bấm Lưu bố cục để áp dụng."] =
            "Drag the boxes to reorder them on the form; choose the width (1/4, 1/3, 1/2, full row), the group (group heading on the form) and whether it shows as a list column. The right panel previews the layout; click Save layout to apply.",
        // luồng duyệt đề nghị thanh toán
        ["Luồng chỉ áp dụng cho đề nghị mua hàng, đơn mua hàng hoặc đề nghị thanh toán."] = "Flows apply only to purchase requests, purchase orders or payment requests.",
        ["Đã duyệt bước của bạn – {0} chuyển bước duyệt tiếp theo."] = "Your step is approved – {0} moves to the next approval step.",
        ["Xem & duyệt"] = "Review & approve", ["thực chi"] = "net payment",
        // trang đề nghị thanh toán / khác (chuỗi có sẵn chưa dịch)
        ["Bỏ chiết khấu"] = "Forfeit discount", ["Bỏ chiết khấu? Thực chi sẽ tăng lên đủ số"] = "Forfeit the discount? The net payment goes back to the full amount",
        ["và đề nghị phải được duyệt lại"] = "and the request must be approved again", ["Đề nghị đang hưởng chiết khấu thanh toán sớm"] = "This request takes an early payment discount", ["chi trước"] = "pay before",
        ["Sẽ khấu trừ khi duyệt"] = "Withheld on approval", ["Thuế GTGT nhà thầu khấu trừ"] = "Foreign contractor VAT withheld", ["Thuế TNDN nhà thầu khấu trừ"] = "Foreign contractor CIT withheld",
        ["Thuế TNCN khấu trừ"] = "Personal income tax withheld", ["Tài khoản NCC {0} vừa đổi – tạm giữ chi đến {1:dd/MM/yyyy HH:mm}."] = "Supplier {0}'s bank account was just changed – payments are held until {1:dd/MM/yyyy HH:mm}.",
        ["-- Mọi người phụ trách --"] = "-- Any person in charge --",
        ["Có nhóm chờ duyệt vượt {0} mục – chỉ hiển thị {0} mục đầu (ưu tiên cao / cũ nhất trước). Xử lý xong sẽ hiện tiếp các mục còn lại."] = "A group has more than {0} items waiting – only the first {0} are shown (highest priority / oldest first). The rest appear once these are handled.",
    };
}
