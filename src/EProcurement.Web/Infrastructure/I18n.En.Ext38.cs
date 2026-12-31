namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: tiêu chí mẫu theo lĩnh vực, tiến độ từng bước gói thầu, trường tùy biến</summary>
    private static Dictionary<string, string> Ext38() => new(StringComparer.Ordinal)
    {
        // tiêu chí mẫu theo lĩnh vực
        ["Đánh giá HSDT – tài chính"] = "Bid evaluation – financial", ["Tiêu chuẩn đánh giá về tài chính"] = "Financial evaluation criteria",
        ["Đánh giá về tài chính"] = "Financial evaluation", ["Đánh giá về tài chính:"] = "Financial evaluation:",
        ["VD: Sửa lỗi, hiệu chỉnh sai lệch; trừ giá trị giảm giá; cộng ưu đãi; xếp hạng theo giá đánh giá thấp nhất…"] = "E.g. correct errors, adjust deviations; deduct discounts; add preference; rank by lowest evaluated price…",
        ["Đã nạp sẵn tiêu chí mẫu theo lĩnh vực {0}:"] = "Template criteria for field {0} were pre-filled:",
        ["Rà soát, sửa cho phù hợp gói trước khi trình duyệt."] = "Review and adjust them to the package before submitting.",
        ["Lĩnh vực của gói: {0} – bộ tiêu chí đúng lĩnh vực được đánh dấu ★ và xếp đầu danh sách chèn."] = "Package field: {0} – criteria sets for this field are marked ★ and listed first.",
        ["Lĩnh vực áp dụng"] = "Applicable fields", ["Mọi lĩnh vực"] = "All fields", ["Bộ chung (không gắn lĩnh vực)"] = "General sets (no field)", ["Chung"] = "General",
        ["Bộ gắn lĩnh vực được nạp sẵn khi lập gói thầu thuộc lĩnh vực đó và xếp đầu danh sách chọn (★)."] = "Sets tagged with a field are pre-filled when creating a tender in that field and listed first (★).",
        ["Để trống = bộ chung cho mọi lĩnh vực. Khi lập gói thầu thuộc lĩnh vực đã chọn, bộ này được nạp sẵn vào hồ sơ mời thầu (nếu là bộ đúng lĩnh vực đầu tiên của loại tiêu chí) và xếp đầu danh sách chọn."] =
            "Leave empty = general set for all fields. When a tender in a selected field is created, this set is pre-filled into the bidding documents (if it is the first set of its kind for that field) and listed first.",
        ["Chưa có bộ tiêu chí phù hợp"] = "No matching criteria set", ["tiêu chí"] = "criteria",
        // tiến độ từng bước gói thầu
        ["Lập kế hoạch & HSMT"] = "Prepare plan & bidding documents", ["Phê duyệt KH & HSMT, phát hành"] = "Approve plan & documents, issue",
        ["Chuẩn bị HSDT – đóng thầu"] = "Bid preparation – bid closing", ["Đánh giá HSDT"] = "Evaluate bids", ["Thương thảo, đàm phán"] = "Contract negotiation",
        ["Thẩm định kết quả"] = "Appraise result", ["Công khai kết quả – hết hạn kiến nghị"] = "Publish result – complaint period ends",
        ["Tiến độ từng bước"] = "Step-by-step progress", ["Tiến độ từng bước gói thầu"] = "Tender step-by-step progress", ["Tiến độ mọi gói thầu"] = "Progress of all tenders",
        ["Các bước gói thầu"] = "Tender steps", ["Thiết lập các bước"] = "Configure steps", ["bước xong"] = "steps done", ["dự kiến ký hợp đồng"] = "expected contract signing",
        ["Quá hạn {0} ngày"] = "{0} days overdue", ["Xong, trễ {0} ngày"] = "Done, {0} days late", ["Đúng hạn"] = "On time", ["Chưa tới"] = "Not yet", ["Chưa đánh dấu"] = "Not marked", ["Các bước sau đã xong – đánh dấu hoàn thành nếu đã làm"] = "Later steps are done – mark it done if it was carried out", ["Không áp dụng"] = "Not applicable",
        ["Cập nhật bước"] = "Update step", ["bổ sung"] = "custom", ["Hạn đặt riêng cho gói thầu này"] = "Due date set for this tender only", ["Hạn riêng cho gói này"] = "Due date for this tender",
        ["Bỏ hạn riêng"] = "Remove own due date", ["Hạn theo thời điểm đóng thầu của HSMT."] = "Due at the bid closing time of the bidding documents.",
        ["Bỏ đánh dấu hoàn thành"] = "Unmark as done", ["Hoàn thành ngày"] = "Completed on",
        ["Hạn mỗi bước = ngày bước trước hoàn thành (chưa xong thì hạn của bước trước) + số ngày cấu hình ở Thiết lập → Các bước gói thầu. Bước hệ thống tự ghi nhận hoàn thành theo dữ liệu gói thầu; bước bổ sung do người phụ trách đánh dấu."] =
            "Each step is due = completion date of the previous step (its due date if not done) + the days set in Settings → Tender steps. System steps are completed automatically from tender data; custom steps are marked by the person in charge.",
        ["Bước hiện tại"] = "Current step", ["Mọi bước hiện tại"] = "Any current step", ["Số / tên gói thầu"] = "Tender number / title", ["Hạn bước"] = "Step due",
        ["Dự kiến ký HĐ"] = "Expected signing", ["Trong hạn"] = "On track", ["{0} bước đã xong trễ"] = "{0} steps finished late", ["Không có gói thầu phù hợp."] = "No matching tenders.",
        ["Mỗi chấm là một bước: xanh lá = xong đúng hạn, vàng = xong trễ, xanh dương = đang thực hiện, đỏ = quá hạn. Hạn tính theo Thiết lập → Các bước gói thầu; người phụ trách có thể đặt hạn riêng cho từng gói."] =
            "Each dot is a step: green = done on time, yellow = done late, blue = in progress, red = overdue. Due dates follow Settings → Tender steps; the person in charge can set a due date per tender.",
        ["Hạn mỗi bước = ngày bước trước hoàn thành (chưa xong thì hạn của bước trước) + số ngày dưới đây. Bước \"Chuẩn bị HSDT – đóng thầu\" theo thời điểm đóng thầu của HSMT (đã kiểm tra thời gian tối thiểu theo luật); bước kiến nghị theo hạn kiến nghị. Bước hệ thống tự ghi nhận hoàn thành theo dữ liệu gói thầu; bước bổ sung (ví dụ: xin ý kiến pháp chế, họp hội đồng) do người phụ trách đánh dấu hoàn thành."] =
            "Each step is due = completion date of the previous step (its due date if not done) + the days below. \"Bid preparation – bid closing\" follows the closing time of the bidding documents (already checked against the legal minimum); the complaint step follows the complaint deadline. System steps are completed automatically from tender data; custom steps (e.g. legal review, board meeting) are marked done by the person in charge.",
        ["Số ngày"] = "Days", ["Đứng sau bước"] = "After step", ["theo thời điểm đóng thầu"] = "by bid closing time", ["theo hạn kiến nghị"] = "by complaint deadline",
        ["Xóa tên để bỏ bước"] = "Clear the name to remove the step", ["Thêm bước bổ sung…"] = "Add a custom step…",
        ["Khôi phục các bước mặc định? Các bước bổ sung sẽ bị xóa."] = "Restore default steps? Custom steps will be removed.", ["Đã khôi phục các bước mặc định."] = "Default steps restored.",
        ["Bước \"{0}\": số ngày từ 0 đến 365."] = "Step \"{0}\": days must be 0 to 365.", ["Nhập tên cho bước bổ sung."] = "Enter a name for the custom step.",
        ["Bước \"{0}\": chọn bước đứng trước."] = "Step \"{0}\": choose the preceding step.", ["Trùng mã bước {0}."] = "Duplicate step key {0}.",
        ["Đã lưu {0} bước ({1} bước bổ sung). Tiến độ các gói thầu được tính lại."] = "Saved {0} steps ({1} custom). Tender progress is recalculated.",
        ["Số ngày từng bước của gói thầu (lập HSMT → ký hợp đồng), bước tùy chọn, bước bổ sung – dùng để theo dõi tiến độ từng bước"] = "Days for each tender step (bidding documents → contract signing), optional and custom steps – used for step-by-step progress",
        ["Không có bước này trong quy trình."] = "This step is not in the process.", ["Gói thầu đã hủy."] = "The tender is cancelled.",
        ["Hạn đóng thầu theo thời điểm đóng thầu của HSMT – sửa HSMT / gia hạn đóng thầu để đổi."] = "Bid closing is due at the closing time of the bidding documents – amend the documents / extend closing to change it.",
        ["Hạn không được trước ngày lập gói thầu."] = "The due date cannot be before the tender was created.", ["Ngày hoàn thành không được ở tương lai."] = "The completion date cannot be in the future.",
        ["Bước hệ thống tự ghi nhận hoàn thành theo dữ liệu gói thầu."] = "System steps are completed automatically from tender data.",
        ["bỏ hạn đặt riêng"] = "removed own due date", ["hạn {0}"] = "due {0}", ["bỏ đánh dấu hoàn thành"] = "unmarked done", ["hoàn thành {0}"] = "done {0}", ["ghi chú"] = "note",
        ["Đã cập nhật bước \"{0}\"."] = "Updated step \"{0}\".",
        ["Gói thầu quá hạn bước"] = "Tender step overdue",
        ["Cảnh báo bên mời thầu và Giám đốc khi gói thầu quá hạn bước hiện tại (theo Thiết lập → Các bước gói thầu; nhắc lại mỗi tuần)"] = "Warn the procuring officer and the Director when a tender is past the due date of its current step (per Settings → Tender steps; repeated weekly)",
        // trường tùy biến
        ["Trường tùy biến"] = "Custom fields", ["Thêm trường tùy biến"] = "Add custom field", ["+ Thêm trường"] = "+ Add field", ["Thông tin bổ sung"] = "Additional information",
        ["Sửa thông tin bổ sung"] = "Edit additional information", ["Cập nhật thông tin bổ sung"] = "Update additional information", ["Đã lưu thông tin bổ sung."] = "Additional information saved.",
        ["Tên trường"] = "Field name", ["Hướng dẫn nhập"] = "Input hint", ["Kiểu dữ liệu"] = "Data type", ["Các lựa chọn (mỗi dòng một giá trị)"] = "Options (one per line)", ["Mỗi dòng một lựa chọn"] = "One option per line",
        ["Bắt buộc nhập"] = "Required", ["Số giá trị"] = "Values",
        ["Văn bản ngắn"] = "Short text", ["Văn bản dài"] = "Long text", ["Chọn một trong danh sách"] = "Choose one from a list", ["Có / không"] = "Yes / no",
        ["Thêm trường thông tin riêng cho gói mua sắm, đề nghị, gói thầu, hợp đồng, nhà cung cấp – không cần sửa mã"] = "Add your own fields to procurement packages, requests, tenders, contracts and suppliers – no code changes",
        ["Trường tùy biến hiện trong form nhập và trang chi tiết của loại chứng từ đã chọn, theo thứ tự dưới đây. Trường đã có dữ liệu không đổi được kiểu dữ liệu; xóa trường đã có dữ liệu thì chỉ ngừng dùng (dữ liệu cũ vẫn xem được)."] =
            "Custom fields appear on the entry form and detail page of the chosen document type, in the order below. A field with data cannot change its data type; deleting a field with data only deactivates it (old data stays visible).",
        ["Chưa có trường tùy biến. Bấm \"+ Thêm trường\" để thêm thông tin riêng của đơn vị vào form."] = "No custom fields yet. Click \"+ Add field\" to add your organisation's own information to forms.",
        ["Trường {0} đã có dữ liệu – ngừng dùng trường này?"] = "Field {0} already has data – deactivate it?", ["Xóa trường {0}?"] = "Delete field {0}?",
        ["Đã có {0} giá trị – không đổi kiểu."] = "Has {0} values – type cannot change.",
        ["Bắt buộc chỉ áp dụng khi lưu form trên web; chứng từ cũ được nhắc nhập khi sửa lại."] = "Required applies when the web form is saved; existing documents are prompted when edited again.",
        ["Nhập tên trường."] = "Enter the field name.", ["Chọn loại chứng từ."] = "Choose the document type.", ["Chọn kiểu dữ liệu."] = "Choose the data type.",
        ["Kiểu chọn cần ít nhất 2 lựa chọn (mỗi dòng một giá trị)."] = "A choice field needs at least 2 options (one per line).",
        ["Trường đã có {0} giá trị – không đổi kiểu dữ liệu / loại chứng từ được. Ngừng dùng trường này rồi tạo trường mới."] = "The field has {0} values – its data type / document type cannot change. Deactivate it and create a new field.",
        ["Không bỏ được lựa chọn đang được dùng: {0}."] = "Options in use cannot be removed: {0}.", ["Đã có trường \"{0}\" cho {1}."] = "Field \"{0}\" already exists for {1}.",
        ["Đã lưu trường \"{0}\" cho {1}."] = "Saved field \"{0}\" for {1}.", ["Đã xóa trường \"{0}\"."] = "Deleted field \"{0}\".",
        ["Trường \"{0}\" đã có dữ liệu nên chỉ ngừng dùng (dữ liệu cũ vẫn giữ và vẫn xem được)."] = "Field \"{0}\" has data, so it was only deactivated (old data is kept and still visible).",
        ["Nhập \"{0}\"."] = "Enter \"{0}\".", ["Đánh dấu \"{0}\"."] = "Tick \"{0}\".", ["\"{0}\" tối đa {1} ký tự."] = "\"{0}\" allows at most {1} characters.",
        ["\"{0}\" phải là số."] = "\"{0}\" must be a number.", ["\"{0}\" phải là ngày hợp lệ."] = "\"{0}\" must be a valid date.", ["\"{0}\": chọn một giá trị trong danh sách."] = "\"{0}\": choose a value from the list.",
        ["Quyết định khấu trừ thuế nhà thầu / TNCN khi duyệt thanh toán."] = "Decides foreign contractor / personal income tax withholding when approving payments.",
        ["Đề nghị đổi tài khoản (có xác minh)"] = "Bank account change requests (verified)", ["Đổi"] = "Change",
    };
}
