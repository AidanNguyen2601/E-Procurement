namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: luồng duyệt cấu hình được, tự chuyển cấp</summary>
    private static Dictionary<string, string> Ext21() => new(StringComparer.Ordinal)
    {
        ["Luồng duyệt"] = "Approval flows", ["Luồng"] = "Flow", ["Thêm luồng duyệt"] = "Add approval flow", ["Sửa luồng duyệt"] = "Edit approval flow",
        ["+ Luồng đơn hàng"] = "+ Purchase order flow", ["+ Luồng đề nghị mua"] = "+ Purchase request flow", ["+ Thêm bước"] = "+ Add step", ["Mẫu đơn hàng vượt ngưỡng"] = "Template: orders over the limit", ["Mẫu đề nghị hai cấp"] = "Template: two-level requests",
        ["Duyệt đơn hàng vượt ngưỡng"] = "Orders over the limit", ["Duyệt đề nghị hai cấp"] = "Two-level request approval",
        ["Chứng từ khớp một luồng đang bật thì duyệt theo các bước của luồng đó. Không khớp luồng nào thì theo quy tắc mặc định: Trưởng bộ phận rồi Giám đốc theo hạn mức ở Ma trận phê duyệt."] = "A document matching an active flow follows that flow's steps. Otherwise the default rule applies: department head, then Director according to the limits in the Approval matrix.",
        ["Nhiều luồng cùng khớp thì ưu tiên luồng theo nhóm hàng, rồi phòng ban, rồi pháp nhân, rồi mức giá trị cao hơn."] = "When several flows match, priority goes to category, then department, then legal entity, then the higher value range.",
        ["Chưa có luồng nào: mọi chứng từ đang duyệt theo quy tắc mặc định."] = "No flows yet: every document follows the default rule.",
        ["Phạm vi áp dụng"] = "Scope", ["Áp dụng cho"] = "Applies to", ["Tên luồng"] = "Flow name", ["Nhập tên luồng"] = "Enter a flow name", ["Mọi pháp nhân"] = "All legal entities", ["Mọi phòng ban"] = "All departments", ["mọi phòng ban"] = "all departments",
        ["Mọi nhóm hàng"] = "All categories", ["mọi nhóm hàng"] = "all categories", ["mọi giá trị"] = "any value", ["từ {0} đ"] = "from {0} VND", ["từ {0} đến dưới {1} đ"] = "from {0} to under {1} VND",
        ["Giá trị từ (đ)"] = "Value from (VND)", ["Đến dưới (đ, để trống = không giới hạn)"] = "To under (VND, blank = no limit)", ["Hạn duyệt không tính thứ Bảy, Chủ nhật"] = "Deadlines skip Saturdays and Sundays", ["Bật luồng này"] = "Enable this flow",
        ["Các bước duyệt"] = "Approval steps", ["Tên bước"] = "Step name", ["Người duyệt"] = "Approver", ["Khi song song"] = "When parallel", ["Chỉ khi trên (đ)"] = "Only above (VND)", ["Hạn (giờ)"] = "Deadline (hours)", ["Quá hạn chuyển cho"] = "Escalate to",
        ["Tất cả duyệt"] = "All must approve", ["Chỉ cần một"] = "Any one", ["Không chuyển"] = "Do not escalate", ["-- Chọn người duyệt --"] = "-- Choose an approver --", ["-- Không có --"] = "-- None --", ["Vai trò: {0}"] = "Role: {0}", ["Xóa bước"] = "Remove step", ["Lưu luồng"] = "Save flow",
        ["Các bước cùng số thứ tự chạy song song. Hạn 0 giờ = không đặt hạn. Quá hạn thì người được chuyển và người duyệt ban đầu đều duyệt được; hệ thống không tự duyệt thay ai."] = "Steps with the same order number run in parallel. 0 hours = no deadline. After a deadline passes, both the escalation contact and the original approver can decide; the system never approves on anyone's behalf.",
        ["Người lập chứng từ không tự duyệt. Quản trị luôn duyệt thay được. Đơn hàng vượt giá trần luôn có thêm bước Giám đốc."] = "Creators cannot approve their own documents. Administrators can always decide. Orders above a ceiling price always get an extra Director step.",
        ["Trưởng bộ phận của phòng đề nghị"] = "Head of the requesting department", ["Trưởng bộ phận {0}"] = "Head of {0}", ["Trưởng đơn vị cấp trên"] = "Manager of the parent unit", ["Người dùng không còn hoạt động"] = "User no longer active",
        ["Đang tắt"] = "Off", ["Xóa luồng duyệt này?"] = "Delete this approval flow?", ["sau {0} giờ chuyển {1}"] = "after {0} hours escalate to {1}",
        ["Thử luồng"] = "Try it", ["Xem ai duyệt"] = "Show approvers", ["Không khớp luồng nào – duyệt theo quy tắc mặc định."] = "No flow matches – the default rule applies.", ["Đi theo luồng"] = "Follows flow", ["Hiện không có ai giữ vai trò này"] = "Nobody currently holds this role", ["{0} giờ"] = "{0} hours",
        ["Luồng chỉ áp dụng cho đề nghị mua hàng hoặc đơn mua hàng."] = "Flows only apply to purchase requests or purchase orders.", ["Khoảng giá trị không hợp lệ."] = "The value range is not valid.", ["Luồng cần ít nhất một bước."] = "A flow needs at least one step.", ["Mỗi bước cần có tên."] = "Every step needs a name.",
        ["Bước \"{0}\": chọn người duyệt."] = "Step \"{0}\": choose an approver.", ["Bước \"{0}\": người nhận khi quá hạn không hợp lệ."] = "Step \"{0}\": the escalation contact is not valid.", ["Bước \"{0}\": người nhận khi quá hạn phải khác người duyệt."] = "Step \"{0}\": the escalation contact must differ from the approver.",
        ["Bước \"{0}\": nhập hạn duyệt (giờ) để chuyển cấp khi quá hạn."] = "Step \"{0}\": enter a deadline in hours to escalate.", ["Bước \"{0}\": thứ tự 1–20, hạn 0–720 giờ, giá trị không âm."] = "Step \"{0}\": order 1–20, deadline 0–720 hours, value not negative.",
        ["Có người duyệt không còn hoạt động – chọn người khác."] = "An approver is no longer active – choose someone else.", ["Số liệu không hợp lệ."] = "The figures are not valid.",
        ["Đã lưu luồng \"{0}\". Áp dụng cho chứng từ gửi duyệt từ bây giờ; chứng từ đang chờ giữ các bước cũ."] = "Flow \"{0}\" saved. It applies to documents submitted from now on; pending documents keep their steps.",
        ["Đã bật luồng \"{0}\"."] = "Flow \"{0}\" enabled.", ["Đã tắt luồng \"{0}\". Chứng từ đang chờ vẫn chạy hết các bước."] = "Flow \"{0}\" disabled. Pending documents finish their steps.", ["Đã xóa luồng \"{0}\". Chứng từ đang chờ vẫn chạy hết các bước."] = "Flow \"{0}\" deleted. Pending documents finish their steps.",

        ["Đang duyệt theo luồng"] = "In approval flow", ["Bước"] = "Step", ["Bước {0}"] = "Step {0}", ["Bước duyệt"] = "Approval step", ["Chưa tới lượt"] = "Not yet", ["Bỏ qua"] = "Skipped",
        ["Duyệt theo luồng cấu hình, xem các bước bên dưới."] = "Follows a configured approval flow, see the steps below.", ["lần trình {0}"] = "submission {0}", ["song song, tất cả phải duyệt"] = "parallel, all must approve", ["song song, chỉ cần một người duyệt"] = "parallel, any one approval is enough",
        ["chuyển cấp cho {0} lúc {1}"] = "escalated to {0} at {1}", ["Đã có người khác duyệt"] = "Someone else approved", ["Không có người duyệt ở bước này"] = "No approver available for this step", ["Người đề nghị giữ cấp duyệt này hoặc cao hơn"] = "The requester holds this approval level or higher",
        ["Phê duyệt bước hiện tại"] = "Approve the current step", ["Phê duyệt Giám đốc"] = "Director approval", ["giá trị"] = "value", ["Đơn mua hàng chờ duyệt ("] = "Purchase orders awaiting approval (",
        ["Chứng từ này không còn chờ bạn duyệt."] = "This document is no longer waiting for your approval.", ["Đã ghi nhận. {0} chuyển bước duyệt kế tiếp."] = "Recorded. {0} moves to the next approval step.", ["Đã gửi {0} theo luồng \"{1}\" – {2}."] = "{0} submitted through flow \"{1}\" – {2}.",
    };
}
