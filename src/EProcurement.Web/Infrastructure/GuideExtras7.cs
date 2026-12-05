namespace EProcurement.Web.Infrastructure;

/// <summary>Chương hướng dẫn cộng tác và theo dõi: bình luận / theo dõi / bộ lọc lưu sẵn, SLA và việc cần làm theo vai trò, nghiệm thu dịch vụ</summary>
public static partial class GuideContent
{
    private static GuideChapter Collab() => new("collab-sla", "Cộng tác, SLA và nghiệm thu dịch vụ", "bell",
        "Bình luận có @nhắc tên, theo dõi chứng từ, lưu bộ lọc, màn hình việc cần làm theo vai trò, thống kê thời gian chờ duyệt và nghiệm thu dịch vụ không có hàng hóa.",
        new[]
        {
            new GuideSection("comments", "Bình luận, theo dõi chứng từ và bộ lọc lưu sẵn", "Mọi người dùng nội bộ",
                "Trao đổi ngay trên chứng từ, nhận thông báo khi có thao tác mới và lưu lại các bộ lọc hay dùng.",
                new[]
                {
                    "Cuối trang chi tiết chứng từ (đề nghị mua, PO, thanh toán, hóa đơn, hợp đồng, thầu, khiếu nại, nghiệm thu dịch vụ…) có khung **Bình luận**. Gõ nội dung và bấm **Gửi**.",
                    "Gõ **@tên_đăng_nhập** để nhắc một người; người đó nhận thông báo kèm đường dẫn tới chứng từ. Bấm **Theo dõi** để nhận thông báo mỗi khi chứng từ có thao tác mới.",
                    "Mở **Chứng từ tôi theo dõi** để xem và bỏ theo dõi. Ở các trang danh sách, nút **Bộ lọc** cho lưu bộ lọc đang áp dụng với một tên gọi và mở lại bằng một cú bấm.",
                },
                new[]
                {
                    "Chỉ @nhắc được người dùng đang hoạt động; mỗi người chỉ nhận một thông báo cho mỗi bình luận.",
                    "Bình luận không sửa hay xóa được để giữ dấu vết; mỗi người lưu tối đa 15 bộ lọc cho mỗi màn hình.",
                    "Bộ lọc chỉ lưu phần truy vấn của địa chỉ trong hệ thống, không lưu địa chỉ ngoài.",
                },
                new[] { new GuideShot("collab-comments", "Khung bình luận, nhắc tên và theo dõi trên chứng từ"), new GuideShot("collab-watching", "Danh sách chứng từ đang theo dõi") }, "/Collab/Watching", "Mở chứng từ tôi theo dõi"),
            new GuideSection("sla", "SLA xử lý chứng từ và việc cần làm theo vai trò", "Giám đốc, Quản trị, Mua hàng, Kế toán",
                "Biết chứng từ nào đang chờ lâu, bước nào là điểm nghẽn, và mỗi vai trò cần xử lý gì ngay khi vào trang chủ.",
                new[]
                {
                    "Trang chủ hiện khối **Việc cần làm** theo vai trò của bạn (mua hàng, kế toán, giám đốc / quản trị, người đề nghị) với số lượng và đường dẫn tới danh sách cần xử lý.",
                    "Mở **SLA xử lý chứng từ** để xem các chứng từ đang chờ quá hạn và thời gian chờ trung bình, trung vị, P90 của từng bước duyệt trong giai đoạn chọn.",
                    "Hạn SLA mặc định 48 giờ, chỉnh ở **Thiết lập → Quy trình duyệt & nghiệm thu**.",
                },
                new[]
                {
                    "Thời gian chờ tính theo lịch sử duyệt giữa hai bước liên tiếp của cùng chứng từ; bước có chữ số (số tiền, mã) được gộp về cùng một tên bước.",
                    "Chứng từ quá hạn gồm đề nghị mua, PO, thanh toán, chuyển ngân sách, giấy báo có và nghiệm thu dịch vụ còn chờ xử lý.",
                },
                new[] { new GuideShot("sla", "Thống kê SLA và các chứng từ chờ quá hạn"), new GuideShot("role-tasks", "Việc cần làm theo vai trò ở trang chủ") }, "/Sla", "Mở SLA"),
            new GuideSection("service-entry", "Nghiệm thu dịch vụ", "Nhân viên mua hàng lập; Giám đốc / Quản trị nghiệm thu",
                "Xác nhận dịch vụ đã thực hiện (bảo trì, tư vấn, thuê…) theo hợp đồng, làm căn cứ thanh toán khi không có phiếu nhận hàng.",
                new[]
                {
                    "Ở hợp đồng, bấm **Nghiệm thu DV** (hoặc mở **Nghiệm thu dịch vụ → Lập mới**), chọn đợt thanh toán liên quan, kỳ thực hiện và nhập từng hạng mục dịch vụ.",
                    "Người nghiệm thu **khác người lập** mở biên bản, tích các hạng mục đạt và bấm **Nghiệm thu** (hoặc **Từ chối** kèm lý do). Số tiền nghiệm thu là tổng các hạng mục đạt.",
                    "Bật **Bắt buộc nghiệm thu dịch vụ trước khi đề nghị thanh toán đợt** ở **Thiết lập → Quy trình duyệt & nghiệm thu** nếu muốn chặn đề nghị thanh toán đợt chưa có biên bản đã nghiệm thu.",
                },
                new[]
                {
                    "Tổng nghiệm thu của hợp đồng không được vượt giá trị hợp đồng.",
                    "Biên bản nháp có thể hủy; biên bản đã nghiệm thu hoặc từ chối không sửa, mọi thao tác ghi vào lịch sử.",
                    "Người lập không tự nghiệm thu, trừ Quản trị; kiểm tra xung đột lợi ích áp dụng như các chứng từ khác.",
                },
                new[] { new GuideShot("service-entries", "Danh sách biên bản nghiệm thu dịch vụ"), new GuideShot("service-entry-details", "Biên bản nghiệm thu: hạng mục đạt và quyết định"), new GuideShot("workflow-settings", "Thiết lập hạn SLA và bắt buộc nghiệm thu dịch vụ") }, "/ServiceEntries", "Mở Nghiệm thu dịch vụ"),
        });
}
