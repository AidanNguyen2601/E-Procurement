namespace EProcurement.Web.Infrastructure;

/// <summary>Chương hướng dẫn bảo vệ dữ liệu cá nhân (Nghị định 13) và chữ ký số CA / xuất dữ liệu đấu thầu</summary>
public static partial class GuideContent
{
    private static GuideChapter PrivacySignature() => new("privacy-signature", "Dữ liệu cá nhân (NĐ 13) và chữ ký số CA", "shield-check",
        "Ghi sổ xử lý, đồng ý, yêu cầu của chủ thể và sự cố dữ liệu cá nhân; xác minh chữ ký số CA trên chứng từ; xuất gói dữ liệu gói thầu.",
        new[]
        {
            new GuideSection("privacy", "Bảo vệ dữ liệu cá nhân (Nghị định 13/2023/NĐ-CP)", "Quản trị (người phụ trách bảo vệ dữ liệu)",
                "Công cụ ghi nhận và truy vết để tuân thủ: sổ hoạt động xử lý, sự đồng ý, yêu cầu của chủ thể trong 72 giờ và thông báo sự cố trong 72 giờ.",
                new[]
                {
                    "Mở **Thiết lập → Bảo vệ dữ liệu cá nhân (NĐ 13)**. Bảng tổng quan cho thấy số yêu cầu đang xử lý, quá hạn và sự cố chưa thông báo.",
                    "**Sổ xử lý**: bấm **Thêm hoạt động mặc định** rồi rà soát lại từng hoạt động (mục đích, nhóm dữ liệu, căn cứ pháp lý, thời hạn lưu, có chuyển ra nước ngoài / dữ liệu nhạy cảm không).",
                    "**Sự đồng ý**: chọn chủ thể, mục đích, ghi nhận đồng ý hoặc rút lại kèm nguồn (văn bản, email, biểu mẫu). Bản ghi mới nhất của từng mục đích là hiệu lực hiện tại.",
                    "**Yêu cầu của chủ thể**: tiếp nhận (truy cập, chỉnh sửa, xóa, rút đồng ý, hạn chế, phản đối); hệ thống tính hạn 72 giờ. Với yêu cầu truy cập, bấm **Tải gói dữ liệu cá nhân (JSON)**. Hoàn thành yêu cầu **xóa** sẽ ẩn danh chủ thể; hoàn thành yêu cầu **rút đồng ý** ghi nhận rút lại mọi mục đích.",
                    "**Sự cố**: ghi nhận thời điểm phát hiện (hạn thông báo cơ quan chuyên trách 72 giờ), sau đó nhập thời điểm đã thông báo và việc đã báo chủ thể; chỉ đóng được sự cố khi đã có thông báo.",
                },
                new[]
                {
                    "Ẩn danh thay họ tên, email, tên đăng nhập bằng mã ẩn danh và khóa tài khoản; chứng từ và lịch sử duyệt vẫn giữ nguyên theo nghĩa vụ lưu trữ nên không còn nhận diện được cá nhân nhưng bản ghi vẫn còn. Không hoàn tác được.",
                    "Không tự ẩn danh tài khoản của chính mình và không ẩn danh Quản trị cuối cùng đang hoạt động.",
                    "Hệ thống chỉ hỗ trợ ghi nhận, nhắc hạn và truy vết. Hồ sơ đánh giá tác động xử lý dữ liệu, thông báo gửi cơ quan chuyên trách và các đánh giá pháp lý do doanh nghiệp thực hiện, không thay thế tư vấn pháp lý.",
                },
                new[] { new GuideShot("privacy", "Tổng quan bảo vệ dữ liệu cá nhân"), new GuideShot("privacy-activities", "Sổ hoạt động xử lý dữ liệu cá nhân"), new GuideShot("privacy-requests", "Yêu cầu của chủ thể dữ liệu và hạn 72 giờ"), new GuideShot("privacy-breaches", "Sự cố vi phạm dữ liệu cá nhân") }, "/Privacy", "Mở Bảo vệ dữ liệu cá nhân"),
            new GuideSection("ca-signature", "Chữ ký số CA trên chứng từ", "Quản trị cấu hình CA; Mua hàng, Kế toán, Giám đốc tải chữ ký",
                "Xác minh chữ ký số (CMS / PKCS#7 tách rời) do chứng thư số của CA được cấp phép tạo ra, gắn vào hợp đồng, gói thầu, PO, thanh toán và các chứng từ khác.",
                new[]
                {
                    "Quản trị mở **CA tin cậy (chữ ký số)** và thêm chứng thư công khai (.cer / .crt / .pem) của các CA được tin cậy. Khóa riêng không bao giờ được nhập vào hệ thống.",
                    "Ở trang chi tiết chứng từ, khung **Chữ ký số CA** có nút **Tải nội dung cần ký**: đây là tệp JSON chuẩn hóa của chứng từ. Người ký ký tệp này bằng USB token / HSM / phần mềm của CA, xuất chữ ký tách rời (.p7s).",
                    "Bấm chọn tệp .p7s rồi **Tải chữ ký lên**. Hệ thống kiểm tra chữ ký khớp nội dung, chứng thư còn hạn và chuỗi dẫn tới CA tin cậy, rồi lưu người ký, CA phát hành, hiệu lực chứng thư.",
                    "Nếu sau đó nội dung chứng từ bị sửa, trạng thái chữ ký chuyển thành **Nội dung đã thay đổi sau khi ký**. Mở **Chữ ký số CA đã lưu** để xem tổng hợp.",
                },
                new[]
                {
                    "Chữ ký đúng nhưng CA chưa nằm trong danh sách tin cậy vẫn được lưu, gắn nhãn **chưa tin cậy**. Chữ ký không khớp nội dung bị từ chối, không lưu.",
                    "**Giới hạn:** hệ thống không tra cứu thu hồi chứng thư (CRL / OCSP) và không gắn dấu thời gian của bên thứ ba; thời điểm ký người ký khai chỉ để tham khảo. Đã kiểm tra tương thích với chữ ký tạo bởi OpenSSL, chưa kiểm thử với từng CA / USB token cụ thể ở Việt Nam.",
                    "Chữ ký này bổ sung, không thay thế chữ ký xác nhận bằng mật khẩu ở các thao tác duyệt nội bộ.",
                },
                new[] { new GuideShot("ca-signature-panel", "Khung chữ ký số CA trên hợp đồng"), new GuideShot("ca-trust", "Danh sách CA tin cậy") }, "/CaSignatures", "Mở Chữ ký số CA"),
            new GuideSection("egp", "Xuất dữ liệu đấu thầu (e-GP)", "Mua hàng, Giám đốc, Kế toán",
                "Xuất gói dữ liệu của gói thầu (thông tin gói, nhà thầu, kết quả, hợp đồng) dạng JSON hoặc XML để đối chiếu và nhập vào hệ thống bên ngoài.",
                new[]
                {
                    "Mở **Xuất dữ liệu đấu thầu (e-GP)**. Mỗi gói thầu có cột **Kiểm tra dữ liệu** liệt kê thiếu sót (ví dụ bên mời thầu hoặc nhà thầu chưa có mã số thuế, giá trúng vượt giá gói thầu).",
                    "Bấm **JSON** hoặc **XML** để tải tệp gói thầu.",
                },
                new[]
                {
                    "**Định dạng nội bộ chuẩn hóa**, đánh dấu `official = false`: chưa phải đặc tả chính thức và chưa được chứng nhận kết nối Hệ thống mạng đấu thầu quốc gia. Cần đối chiếu đặc tả hiện hành của cơ quan quản lý và xây bộ chuyển đổi trước khi dùng để nộp thật.",
                    "Mã số thuế bên mời thầu lấy từ **Pháp nhân của tập đoàn**; nhớ khai mã số thuế để gói dữ liệu đủ điều kiện xuất.",
                },
                new[] { new GuideShot("egp", "Danh sách gói thầu và kiểm tra dữ liệu trước khi xuất") }, "/Egp", "Mở Xuất dữ liệu e-GP"),
        });
}
