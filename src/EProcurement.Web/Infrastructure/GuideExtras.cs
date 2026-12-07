namespace EProcurement.Web.Infrastructure;

/// <summary>
/// Phần chi tiết của sổ tay: bảng trường nhập, bảng trạng thái, quy tắc tự kiểm tra, ví dụ, sự cố thường gặp cho từng mục;
/// các mục và chương bổ sung. Số liệu ngưỡng lấy theo cấu hình mặc định của hệ thống (Quản trị có thể đổi).
/// Định dạng: Fields "Tên|Ý nghĩa|Quy tắc" – Statuses "Trạng thái|Ý nghĩa|Bước tiếp" – Trouble "Triệu chứng|Cách xử lý".
/// </summary>
public static partial class GuideContent
{
    private static IReadOnlyList<GuideChapter>? _chapters;
    public static IReadOnlyList<GuideChapter> Chapters => _chapters ??= Build();

    private static GuideShot Pm(string file, string caption, params string[] legend) => new(file, caption, legend);

    private sealed record Extra(string[]? Fields = null, string[]? Statuses = null, string[]? Rules = null, string[]? Example = null, string[]? Trouble = null, GuideShot[]? Shots = null);

    private static readonly Dictionary<string, Extra> Extras = new()
    {
        ["login"] = new(
            Fields: new[] { "Tên đăng nhập|Tài khoản do Quản trị cấp (ví dụ admin, buyer, director, ketoan.tt)|Không phân biệt hoa thường", "Mật khẩu|Mật khẩu của bạn|Phân biệt hoa thường; mật khẩu mẫu của tài khoản dùng thử là Abc@123", "Ghi nhớ đăng nhập|Giữ phiên đăng nhập trên máy này|Không bật trên máy dùng chung", "Mã 6 số (2FA)|Mã từ ứng dụng xác thực trên điện thoại|Chỉ hỏi nếu tài khoản đã bật 2FA" },
            Rules: new[] { "Sai mật khẩu nhiều lần liên tiếp thì tài khoản bị khóa tạm thời, thông báo cho biết thời điểm được mở.", "Vai trò do Quản trị chọn là **bắt buộc 2FA** (Thiết lập → Bảo mật đăng nhập): chưa bật thì chỉ vào được trang bật 2FA.", "Tài khoản bị khóa / ngưng hoạt động không đăng nhập được dù đúng mật khẩu." },
            Trouble: new[] { "Báo tài khoản bị khóa|Chờ hết thời gian khóa ghi trong thông báo hoặc nhờ Quản trị mở khóa ở Phân quyền người dùng.", "Mất điện thoại (2FA)|Dùng mã khôi phục đã lưu; nếu không còn, nhờ Quản trị **Đặt lại 2FA** của bạn.", "Đăng nhập xong bị đưa tới trang bật 2FA|Vai trò của bạn bắt buộc 2FA: mở ứng dụng xác thực, quét mã QR, nhập mã 6 số để bật." }),

        ["layout"] = new(
            Fields: new[] { "Menu trái / Tìm chức năng|Danh sách nhóm chức năng, ô lọc nhanh|Chỉ hiện chức năng bạn có quyền", "Nút Đề nghị mua hàng|Mở form tạo đề nghị|Có ở mọi trang", "Chuông|Số thông báo chưa đọc|Bấm để mở danh sách và đến chứng từ", "VI / EN|Đổi ngôn ngữ giao diện|Nhớ theo trình duyệt", "Tên người dùng|Menu: Thông báo, Sổ tay, Kịch bản nghiệp vụ, Giao diện, Đổi mật khẩu, Bảo mật, Đăng xuất|Trưởng bộ phận / Giám đốc có thêm Ủy quyền duyệt" },
            Shots: new[] { Pm("dashboard", "Dashboard (tài khoản Ban Giám đốc) với các vùng được đánh số", "Menu nhóm chức năng bên trái – bấm tên nhóm để mở / thu gọn", "Ô tìm chức năng – gõ vài chữ để lọc menu", "Nút tạo nhanh Đề nghị mua hàng, có ở mọi trang", "Chuông thông báo – số đỏ là thông báo chưa đọc", "Tên người dùng, vai trò, phòng ban – bấm để mở menu tài khoản (Đổi mật khẩu, Bảo mật, Giao diện, Sổ tay, Đăng xuất)", "Thẻ số liệu nhanh: chứng từ chờ duyệt, PR chờ mua hàng, RFQ đang nhận báo giá, PO giao trễ", "Tùy chỉnh Dashboard – thêm, sắp xếp, đổi kích thước các ô số liệu"), P("appearance", "Trang Giao diện: chọn vị trí menu, màu chủ đạo, phông chữ") }),

        ["notify"] = new(
            Fields: new[] { "Loại thông báo|Cần xử lý (việc đang chờ bạn) hoặc Cảnh báo (hết hạn, vượt ngưỡng, rủi ro)|Quản trị bật / tắt kênh theo loại ở Mẫu thông báo", "Kênh nhận|Trong hệ thống, email, Teams, Zalo|Email chỉ gửi cho người có email và chưa tắt nhận", "Hạn nhắc|Số ngày báo trước (hạn báo giá, đóng thầu, hợp đồng, bảo lãnh, hồ sơ pháp lý…)|Quản trị chỉnh ở Thiết lập → Cảnh báo" },
            Rules: new[] { "Mỗi cảnh báo chỉ gửi **một lần cho mỗi người**; riêng nhắc duyệt chứng từ chờ lâu được nhắc lại mỗi tuần.", "Hệ thống quét định kỳ; Quản trị có thể bấm **Lưu và quét ngay** để kiểm tra." }),

        ["roles"] = new(
            Fields: new[] { "Người đề nghị (requester)|Lập và theo dõi đề nghị của phòng|Không duyệt, không mua", "Trưởng bộ phận (approver)|Duyệt đề nghị và kế hoạch phòng mình|Có thể ủy quyền khi vắng", "Ban Giám đốc (director)|Duyệt cấp cao: đề nghị vượt ngưỡng, KHLCNT, kết quả lựa chọn, PO vượt ngưỡng, thanh toán, quyết toán|Ký bằng mật khẩu", "Nhân viên mua hàng (buyer)|Gom gói, lựa chọn nhà cung cấp, hợp đồng, PO, nhận hàng|Trưởng nhóm / tổ đánh giá dùng cùng vai trò", "Kế toán (ketoan.tt, ketoan.tp)|Hóa đơn, đối chiếu, đề nghị thanh toán, chi; thẩm định (ketoan.tp)|Xác nhận đường cơ sở tiết kiệm", "Quản trị hệ thống (admin)|Người dùng, phân quyền, danh mục, thiết lập, tích hợp, dữ liệu mẫu|Luôn đủ quyền", "Nhà cung cấp|Chỉ dùng Cổng nhà cung cấp|Tài khoản riêng, đăng nhập bằng email" }),

        ["list"] = new(
            Shots: new[] { Pm("purchase-orders", "Danh sách đơn hàng với bộ lọc thời gian và thanh công cụ của bảng", "Năm – lọc theo năm của ngày đặt hàng", "Từ ngày (kèm Đến ngày bên cạnh) – lọc theo khoảng ngày", "Chọn nhanh – điền sẵn khoảng ngày thông dụng", "Lọc – áp dụng tất cả điều kiện", "Xuất Excel – tải bảng đang xem", "Cột – ẩn / hiện, đổi thứ tự cột"), P("pr-list", "Danh sách đề nghị mua hàng: lọc, trạng thái, phân trang phía máy chủ và nút Xuất Excel riêng") },
            Fields: new[] { "Năm|Lọc chứng từ theo năm của ngày chính (ngày đề nghị, ngày đặt hàng, ngày ký…)|Bị bỏ qua nếu nhập Từ ngày / Đến ngày", "Từ ngày – Đến ngày|Khoảng ngày; để trống một đầu = không giới hạn|Đến ngày tính trọn ngày; từ ngày lớn hơn đến ngày thì hệ thống tự đổi chỗ và báo", "Chọn nhanh|Hôm nay, 7 / 30 / 90 ngày qua, tháng này, tháng trước, quý này, từ đầu năm, xóa lọc|Điền sẵn khoảng ngày", "Trạng thái|Lọc theo trạng thái chứng từ|Trên trang Hóa đơn, Thanh toán, thẻ trạng thái đặt lại điều kiện thời gian", "Tìm kiếm / từ khóa|Tìm theo số, tiêu đề, nhà cung cấp…|Gõ một phần là đủ", "Cột|Ẩn / hiện, đổi thứ tự, đổi độ rộng|Nhớ cho từng bảng trong trình duyệt", "Số dòng mỗi trang|10 / 25 / 50 / 100 / Tất cả|Nhớ cho từng bảng; Yêu cầu mua sắm và Thông báo dùng ô Hiển thị … dòng / trang", "Xuất Excel|Tải bảng ra .xlsx|Các cột đang hiện, mọi dòng; tối đa 50.000 dòng" },
            Rules: new[] { "Ngày dùng để lọc: PR – ngày đề nghị; PO – ngày đặt hàng; RFQ – ngày phát hành; gói mua sắm, gói thầu, KHLCNT, RFI/RFP – ngày tạo; hợp đồng – ngày ký; phiếu nhận hàng – ngày nhận; hóa đơn – ngày hóa đơn; thanh toán – ngày đề nghị; nghiệm thu – ngày nghiệm thu; đấu giá – giờ bắt đầu.", "Trang Theo dõi tiết kiệm và Tờ trình chỉ định lọc theo năm (vì chỉ tiêu tính theo năm)." },
            Example: new[] { "Mở **Đơn mua hàng** (đăng nhập buyer).", "Ở **Chọn nhanh** chọn **Tháng trước** → hai ô ngày được điền → bấm **Lọc**.", "Bấm **Cột**, bỏ chọn cột không cần, kéo cột **Tổng giá trị** lên gần đầu.", "Chọn **100** dòng ở chân bảng để xem nhiều hơn.", "Bấm **Xuất Excel**: file có đúng các cột vừa chọn; cột ngày và tiền đã là kiểu ngày / số để tính tổng trong Excel." },
            Trouble: new[] { "Lọc xong không thấy chứng từ cần tìm|Kiểm tra bộ lọc thời gian (có thể đang để năm cũ) và trạng thái; bấm **Xóa lọc thời gian**.", "Xuất Excel báo quá nhiều dòng|Thu hẹp bộ lọc rồi xuất lại (tối đa 50.000 dòng).", "Không thấy nút Xuất Excel|Trang đó tắt xuất hoặc đây là Cổng nhà cung cấp; danh sách Yêu cầu mua sắm có nút Xuất Excel màu xanh riêng." }),

        ["sign"] = new(
            Shots: new[] { Pm("approvals", "Chờ tôi duyệt (Ban Giám đốc): các nhóm chứng từ cần quyết định", "Nhóm chứng từ: Đề nghị mua hàng (số lượng trong ngoặc)", "Nhãn Vượt ngân sách – cần ghi ý kiến khi duyệt", "Cấp duyệt hiện tại của chứng từ", "Ô Ý kiến (bắt buộc khi từ chối / trả lại)", "Ô Mật khẩu ký – mật khẩu đăng nhập của bạn", "Nút Duyệt", "Nút Từ chối / Trả lại") },
            Fields: new[] { "Ý kiến|Nhận xét của người duyệt|Bắt buộc khi Từ chối / Trả lại; nên ghi cả khi duyệt vượt ngân sách", "Mật khẩu ký|Mật khẩu đăng nhập của bạn, dùng làm chữ ký xác nhận|Sai thì không ghi nhận quyết định", "Duyệt|Đồng ý, chuyển bước tiếp theo|Ghi tên, giờ vào nhật ký", "Từ chối / Trả lại|Không đồng ý hoặc yêu cầu chỉnh sửa|Người lập nhận thông báo kèm lý do" },
            Rules: new[] { "Quyết định phê duyệt phải ký xác nhận bằng mật khẩu (cấu hình mặc định bật).", "Người duyệt chỉ thấy các chứng từ đang chờ đúng cấp của mình trong **Chờ tôi duyệt**.", "Ủy quyền: trong thời gian ủy quyền, người được ủy quyền duyệt thay **ở cấp của người ủy quyền**; nhật ký ghi rõ \"duyệt thay\"." },
            Trouble: new[] { "Không thấy chứng từ cần duyệt|Chứng từ chưa tới cấp của bạn, hoặc đã được người được ủy quyền duyệt; kiểm tra Nhật ký của chứng từ.", "Bấm Duyệt báo sai mật khẩu ký|Nhập đúng mật khẩu đăng nhập hiện tại; vừa đổi mật khẩu thì dùng mật khẩu mới." }),

        ["attach"] = new(
            Rules: new[] { "Mỗi tệp tối đa **10 MB** (Quản trị đổi được) và chỉ nhận các định dạng **.pdf, .jpg, .jpeg, .png, .doc, .docx, .xls, .xlsx, .msg, .eml, .txt, .zip**; tệp sai định dạng hoặc quá lớn bị từ chối kèm thông báo.", "Tệp đã tải lên được ghi vào nhật ký (ai, khi nào).", "Chứng từ đã duyệt: chỉ thêm tệp minh chứng, không sửa nội dung." }),

        ["pr-create"] = new(
            Shots: new[] { Pm("pr-create", "Biểu mẫu tạo đề nghị mua hàng (tài khoản Người đề nghị)", "Nội dung đề nghị – tên ngắn của nhu cầu (bắt buộc)", "Ngày cần hàng", "Mức độ: Bình thường / Gấp / Khẩn cấp", "Mục đích sử dụng – lý do cần mua", "Bảng chi tiết hàng hóa / dịch vụ: chọn hàng, diễn giải, ĐVT, số lượng, đơn giá dự toán; thành tiền và tổng tự tính", "Thêm một dòng hàng", "Lưu nháp – lưu chưa gửi, sửa tiếp được", "Lưu & gửi duyệt – chuyển cho Trưởng bộ phận") },
            Fields: new[] { "Số PR|Mã đề nghị, tự sinh khi lưu|Mặc định dạng PR-năm-số thứ tự (ví dụ PR-2026-0004); Quản trị đổi ở Thiết lập → Mã tự sinh", "Nội dung đề nghị|Tên ngắn của nhu cầu|Bắt buộc", "Ngày cần hàng|Ngày cần nhận hàng|Bắt buộc; nên đặt đủ thời gian cho lựa chọn nhà cung cấp theo hình thức", "Mức độ|Bình thường / Gấp / Khẩn cấp|Chỉ ảnh hưởng thứ tự ưu tiên xử lý", "Mục đích sử dụng|Lý do cần mua|Người duyệt đọc kỹ mục này", "Hàng hóa (danh mục)|Chọn mặt hàng đã có trong danh mục để tự điền ĐVT và đơn giá tham khảo|Chọn “Hàng ngoài danh mục” để nhập tay", "Diễn giải / quy cách|Mô tả cụ thể hàng, thông số|Càng rõ càng ít bị trả lại", "ĐVT|Đơn vị tính|Tự điền khi chọn từ danh mục", "Số lượng|Số lượng cần mua|Lớn hơn 0", "Đơn giá dự toán|Giá dự kiến (trước VAT)|Lấy từ danh mục / ngân hàng giá nếu có", "Thành tiền / Cộng|Số lượng × đơn giá; tổng dự toán|Tự tính" },
            Rules: new[] { "**Ngưỡng Giám đốc:** tổng dự toán vượt **50.000.000 đ** thì sau Trưởng bộ phận phải có Ban Giám đốc duyệt (cấu hình mặc định; Quản trị đặt hạn mức riêng theo phòng ban).", "**Kiểm soát ngân sách:** hệ thống so tổng dự toán với ngân sách còn lại của phòng (và nhóm hàng); mặc định **cảnh báo** — người duyệt phải ghi ý kiến khi duyệt vượt; từ **90%** ngân sách đã dùng có cảnh báo.", "Đề nghị chưa có trong **kế hoạch mua sắm năm** đã duyệt của phòng được gắn nhãn “Ngoài kế hoạch” để người duyệt cân nhắc.", "Đề nghị gửi duyệt rồi thì khóa; chỉ sửa được khi ở trạng thái Nháp hoặc bị trả lại." },
            Example: new[] { "Đăng nhập **requester** (Trần Văn Nam – Phòng CNTT) và bấm **Đề nghị mua hàng**.", "Nội dung: “Mua laptop cho nhân viên mới”; Ngày cần hàng: 15 ngày sau; Mức độ: Bình thường; Mục đích: “Trang bị cho 3 nhân viên bắt đầu làm việc tháng sau”.", "Dòng 1: chọn mặt hàng laptop trong danh mục, số lượng 3, đơn giá dự toán 22.000.000 → thành tiền 66.000.000.", "Tổng 66.000.000 đ vượt 50 triệu nên sẽ cần cả Trưởng bộ phận và Giám đốc duyệt. Bấm **Lưu & gửi duyệt**.", "Trạng thái chuyển **Chờ trưởng bộ phận duyệt**; người duyệt nhận thông báo, bạn theo dõi ở Yêu cầu mua sắm." },
            Trouble: new[] { "Không chọn được mặt hàng|Mặt hàng chưa có trong danh mục: chọn “Hàng ngoài danh mục” và nhập tay, hoặc nhờ bộ phận mua hàng thêm vào Hàng hóa & nhóm hàng.", "Gửi duyệt bị báo thiếu thông tin|Đọc dòng đỏ: thường thiếu nội dung, ngày cần hàng hoặc dòng hàng có số lượng 0.", "Cần sửa đề nghị đã gửi|Nhờ người duyệt **Trả lại**, hoặc nếu chưa ai duyệt, hủy đề nghị (có lý do) và lập lại." }),

        ["pr-approve"] = new(
            Shots: new[] { Pm("approvals", "Chờ tôi duyệt – mục Đề nghị mua hàng", "Nhóm Đề nghị mua hàng", "Cảnh báo Vượt ngân sách", "Cấp duyệt: Chờ Giám đốc duyệt", "Ô Ý kiến", "Ô Mật khẩu ký", "Duyệt", "Từ chối"), P("pr-details", "Chi tiết một đề nghị: thông tin, hàng hóa, nút phê duyệt và nhật ký") },
            Statuses: new[] { "Nháp|Đang soạn, chưa gửi|Người lập sửa và **Gửi duyệt**", "Chờ trưởng bộ phận duyệt|Đã gửi, chờ cấp phòng|Trưởng bộ phận **Duyệt** hoặc **Từ chối**", "Chờ Giám đốc duyệt|Vượt ngưỡng hoặc phải lên cấp cao|Giám đốc **Duyệt** hoặc **Từ chối**", "Đã duyệt|Đủ cấp duyệt, chờ mua hàng|Mua hàng gom gói hoặc đặt hàng theo hình thức", "Đang mua hàng|Đã đưa vào gói / đơn hàng|Theo dõi theo gói, PO", "Hoàn tất|Nhu cầu đã được đáp ứng|—", "Từ chối|Bị từ chối kèm lý do|Người lập có thể lập đề nghị mới", "Đã hủy|Người lập / mua hàng hủy kèm lý do|—" },
            Rules: new[] { "Phê duyệt theo thứ tự: Trưởng bộ phận → (nếu vượt ngưỡng) Ban Giám đốc.", "Từ chối bắt buộc có ý kiến; duyệt vượt ngân sách bắt buộc ghi ý kiến giải trình.", "Đề nghị của hợp đồng khung hiển thị “Đặt hàng theo hợp đồng khung”: đơn giá đã chọn qua đấu thầu, không chào giá lại." },
            Example: new[] { "Đăng nhập **approver** (Trưởng bộ phận CNTT), vào **Chờ tôi duyệt** → mục Đề nghị mua hàng.", "Mở một PR, xem Dự toán 66.000.000 và nhãn Vượt ngân sách (nếu có).", "Nhập ý kiến “Đồng ý, ưu tiên cấu hình tiêu chuẩn”, nhập mật khẩu ký, bấm **Duyệt**.", "PR chuyển **Chờ Giám đốc duyệt**; đăng nhập **director**, thực hiện tương tự → **Đã duyệt**." }),

        ["pr-track"] = new(
            Fields: new[] { "Phạm vi|Của tôi / Tất cả (bộ phận mua hàng, Giám đốc)|Người đề nghị chỉ thấy đề nghị của mình hoặc phòng mình", "Trạng thái|Nháp … Hoàn tất|Xem bảng trạng thái ở mục 4.2", "Phòng ban, từ khóa|Lọc theo phòng và nội dung|—" },
            Trouble: new[] { "Đề nghị đã duyệt nhưng chưa thấy đơn hàng|Mua hàng cần gom vào gói và chọn hình thức lựa chọn; hỏi bộ phận mua hàng hoặc xem mục “Thuộc gói mua sắm” trong chi tiết PR.", "Muốn hủy đề nghị|Trong chi tiết đề nghị, nhập **Lý do hủy** và bấm **Hủy đề nghị** (khi chưa vào gói hoặc đơn hàng đang xử lý)." }),

        ["plan-year"] = new(
            Fields: new[] { "Năm|Năm kế hoạch|Mỗi phòng một kế hoạch cho mỗi năm", "Phòng ban|Phòng lập kế hoạch|Theo phòng của người lập", "Hàng hóa, số lượng, đơn giá dự kiến|Nhu cầu cả năm|Đơn giá dự kiến để ước tính ngân sách", "Quý cần hàng|Quý dự kiến cần nhận|Dùng để gom nhu cầu các phòng", "Ghi chú|Thuyết minh|—" },
            Statuses: new[] { "Nháp|Đang soạn|**Lưu nháp** hoặc **Lưu & trình Giám đốc**", "Chờ Giám đốc duyệt|Đã trình|Giám đốc duyệt hoặc trả lại", "Đã duyệt|Có hiệu lực|Đến kỳ tạo đề nghị từ kế hoạch; Mua hàng gom nhu cầu cùng loại", "Trả lại|Giám đốc trả lại kèm ý kiến|Sửa theo ý kiến, gửi lại" },
            Rules: new[] { "Mua hàng gom nhu cầu cùng loại của các phòng để tổ chức lựa chọn nhà cung cấp **một lần**.", "Đề nghị phát sinh ngoài kế hoạch được gắn nhãn “Ngoài kế hoạch mua sắm năm”." }),

        ["budget"] = new(
            Fields: new[] { "Năm|Năm ngân sách|—", "Phòng ban|Phòng được cấp ngân sách|—", "Nhóm hàng|Giới hạn theo nhóm (tùy chọn)|Để trống = chung cả phòng", "Ngân sách (đ, trước VAT)|Hạn mức chi|Số dương", "Ghi chú|Căn cứ cấp ngân sách|—" },
            Rules: new[] { "Cách kiểm soát: **Tắt / Cảnh báo / Chặn** (mặc định Cảnh báo – người duyệt phải ghi ý kiến khi duyệt vượt).", "Từ **90%** ngân sách đã dùng, hệ thống gửi cảnh báo cho người phụ trách (ngưỡng đổi ở Thiết lập → Cảnh báo, mục Ngân sách).", "“Đã dùng” tính từ các đề nghị / đơn hàng đã duyệt trở lên." }),

        ["package"] = new(
            Shots: new[] { P("packages", "Danh sách gói mua sắm"), Pm("package-details", "Chi tiết một gói (tài khoản mua hàng)", "Thanh tiến độ gói: Gom đề nghị → Đưa vào KHLCNT → Giám đốc duyệt → Lựa chọn NCC → Hoàn tất", "Sửa gói – đổi thông tin, lĩnh vực, nguồn vốn", "Lập KHLCNT với gói này – trình kế hoạch lựa chọn nhà cung cấp", "Khung Rủi ro gói: điểm, Đánh giá rủi ro, Xuất hồ sơ lưu trữ", "Khung Quyền theo gói: phân người sửa / chỉ xem", "Nhật ký: ai làm gì, khi nào") },
            Fields: new[] { "Số gói|Mã gói, tự sinh (GM-năm-STT)|—", "Tên gói mua sắm|Tên gọi gói|Bắt buộc", "Giá gói (trước VAT)|Giá trị gói dùng để chọn hình thức và hạn mức|Để 0 = bằng tổng dự toán các PR đã chọn", "Lĩnh vực mua sắm|Hàng hóa / Xây lắp / Dịch vụ tư vấn / Dịch vụ phi tư vấn / Hỗn hợp|Lĩnh vực chính quyết định bộ hạn mức và thời gian", "Lĩnh vực khác của gói|Tích thêm nếu gói hỗn hợp|Thời gian chuẩn bị HSDT lấy mức **chặt nhất**", "Nguồn vốn|Chọn từ danh mục|—", "Hình thức lựa chọn NCC|Mua trực tiếp / Chỉ định thầu / Chào hàng cạnh tranh / Đấu thầu rộng rãi|Hệ thống gợi ý theo giá; chọn kém cạnh tranh hơn gợi ý phải nêu **lý do**", "Lý do chọn hình thức|Giải thích|Bắt buộc khi chỉ định thầu hoặc kém cạnh tranh hơn gợi ý", "Phương thức|Một giai đoạn một túi / hai túi hồ sơ|Áp dụng khi đấu thầu", "Loại hợp đồng|Chọn từ danh mục|—", "Thời gian thực hiện HĐ (ngày)|Thời gian thực hiện dự kiến|—", "Thời gian bắt đầu tổ chức LCNT|Mốc bắt đầu lựa chọn|—", "Tổ triển khai|Nhóm phụ trách|Từ danh mục", "Chi phí chung / Lợi nhuận / Dự phòng / VAT (%)|Hệ số tính dự toán BOQ|Dùng khi lập BOQ", "Biện pháp kiểm soát rủi ro|Cách giảm rủi ro|Bắt buộc khi gói từ 40 điểm rủi ro", "Phạm vi cung cấp|Hàng hóa / dịch vụ, ĐVT, đơn giá dự toán, thành tiền của gói|Lấy từ các PR đã chọn" },
            Statuses: new[] { "Nháp|Đang gom đề nghị / soạn thông tin|**Lập KHLCNT với gói này**", "Trong KHLCNT chờ duyệt|Đã đưa vào kế hoạch lựa chọn nhà cung cấp, chờ trình / duyệt|Giám đốc duyệt KHLCNT", "Đã duyệt – chờ lựa chọn NCC|KHLCNT đã duyệt|Lập hồ sơ chào giá / HSMT / chỉ định / đơn mua trực tiếp", "Đang lựa chọn / thực hiện|Đã có hồ sơ lựa chọn hoặc đơn hàng|Theo dõi, nhận hàng, thanh toán", "Hoàn tất|Đã hoàn thành|Lưu trữ hồ sơ", "Đã hủy|Gói bị hủy kèm lý do; các PR được giải phóng để gom lại|—" },
            Rules: new[] { "**Gợi ý hình thức** (mặc định): có PO tham chiếu hợp lệ → **mua sắm trực tiếp**; dự toán ≤ **5 tỷ đồng** → **chào hàng cạnh tranh**; vượt → **đấu thầu rộng rãi**; dưới hạn mức chỉ định thầu (**100 triệu đồng** trước VAT) có thể **chỉ định thầu**.", "Mua sắm trực tiếp: PO tham chiếu phải đặt trong vòng **12 tháng** và tổng khối lượng mua không vượt **130%** khối lượng PO tham chiếu.", "Gói đã có hồ sơ lựa chọn hoặc đơn hàng đang xử lý không hủy được.", "Giai đoạn và hạn mức thời gian của gói tính theo giá gói, lĩnh vực và hình thức (Thiết lập → Hạn mức & thời gian gói)." },
            Example: new[] { "Đăng nhập **buyer**, vào **Gói mua sắm** → tạo gói; tích hai PR đã duyệt của Phòng CNTT.", "Hệ thống tính **Tổng dự toán các PR đã chọn** và hiện **Gợi ý hình thức** (ví dụ dự toán 800 triệu → chào hàng cạnh tranh).", "Chọn Lĩnh vực: Hàng hóa; Nguồn vốn: Vốn doanh nghiệp; Loại hợp đồng: Đơn giá cố định; Tổ triển khai: Tổ mua sắm.", "Bấm **Lưu gói**. Trong chi tiết gói bấm **Lập KHLCNT với gói này** để trình duyệt." },
            Trouble: new[] { "Không thấy đề nghị để gom|Chỉ các PR **Đã duyệt** và chưa thuộc gói nào mới hiện; kiểm tra trạng thái PR.", "Không hủy được gói|Gói đã có hồ sơ lựa chọn hoặc PO đang xử lý; hủy các hồ sơ đó trước.", "Báo thiếu lý do chọn hình thức|Hình thức bạn chọn kém cạnh tranh hơn gợi ý: nhập lý do vào ô tương ứng." }),

        ["boq"] = new(
            Rules: new[] { "BOQ phân cấp (hạng mục cha – con); tổng BOQ so với giá gói, **khác giá gói thì có nhãn cảnh báo**.", "Mỗi lần thay đổi lưu **phiên bản** BOQ; hợp đồng giữ bản BOQ gốc khi có phụ lục.", "Cơ cấu giá tách vật liệu / nhân công / máy; dự phòng, chi phí chung, lợi nhuận, VAT lấy theo hệ số của gói." },
            Trouble: new[] { "Tổng BOQ khác giá gói|Điều chỉnh giá gói ở Sửa gói hoặc điều chỉnh BOQ cho khớp trước khi trình KHLCNT.", "Biểu tượng ⓓ không có giá|Ngân hàng giá chưa có giá của vật tư đó; thêm giá ở Ngân hàng giá → Lịch sử giá." }),

        ["risk"] = new(
            Fields: new[] { "Giá sát ngưỡng hình thức|Giá gói gần ngưỡng đổi hình thức|Tự chấm", "Chia nhỏ gói|Nhiều gói cùng nhóm / cùng thời gian|Tự chấm", "Dự toán thiếu căn cứ hoặc lệch ngân hàng giá|Không có căn cứ giá hoặc chênh nhiều|Tự chấm", "Hình thức không cạnh tranh|Chỉ định, mua trực tiếp|Tự chấm", "Ít nhà cung cấp|Nguồn cung hẹp|Tự chấm", "Yếu tố thủ công|Người lập gói tích thêm|Nút Đánh giá rủi ro" },
            Rules: new[] { "Mức rủi ro: dưới **20** điểm là **Thấp**, từ **20** đến dưới **40** là **Trung bình**, từ **40 điểm** là **Cao** và phải có biện pháp kiểm soát.", "Trình KHLCNT có gói rủi ro cao chưa nêu biện pháp kiểm soát bị **chặn** kèm thông báo." }),

        ["khlcnt"] = new(
            Fields: new[] { "Số KHLCNT|Mã kế hoạch, tự sinh (KH-năm-STT)|—", "Tên kế hoạch|Tên gọi|Bắt buộc", "Căn cứ lập kế hoạch|Văn bản, quyết định làm căn cứ|Nên ghi rõ", "Ý kiến phê duyệt|Ý kiến của Giám đốc|Hiện sau khi duyệt / trả lại" },
            Statuses: new[] { "Nháp|Đang lập, thêm / bớt gói|**Trình duyệt**", "Chờ Giám đốc duyệt|Đã trình|Giám đốc duyệt hoặc trả lại", "Đã phê duyệt|Gói trong kế hoạch được tổ chức lựa chọn|Lập hồ sơ lựa chọn nhà cung cấp", "Trả lại|Kèm ý kiến|Sửa và trình lại" }),

        ["choose"] = new(
            Fields: new[] { "Mua sắm trực tiếp|Mua thêm từ nhà cung cấp đã có PO trước đó|PO tham chiếu trong 12 tháng, khối lượng ≤ 130%", "Chỉ định thầu|Một nhà cung cấp theo tờ trình|Giá sau thương thảo ≤ 100 triệu (trước VAT); vượt chỉ khi khẩn cấp", "Chào hàng cạnh tranh|Mời ≥ 3 nhà cung cấp báo giá|Dự toán ≤ 5 tỷ; tối thiểu 5 ngày làm việc từ phát hành đến hạn nộp", "Đấu thầu rộng rãi|Mời thầu công khai|Dự toán vượt 5 tỷ; thời gian chuẩn bị HSDT ≥ 18 ngày (quốc tế 35)" }),

        ["rfq"] = new(
            Fields: new[] { "Gói mua sắm|Gói được lấy hàng để chào giá|Chỉ gói đã duyệt trong KHLCNT", "Nhà cung cấp được mời|Danh sách mời; có nhãn “đạt sơ tuyển”|Tối thiểu 3 nhà cung cấp", "Ngày phát hành / Hạn nộp|Khoảng thời gian nhận báo giá|Tối thiểu 5 ngày làm việc (không tính thứ Bảy, Chủ nhật)", "Trọng số giá / kỹ thuật / tiến độ (%)|Cách chấm điểm|Tổng = 100", "Phương pháp đánh giá|Giá thấp nhất hoặc chấm điểm có trọng số|Quyết định bảng xếp hạng", "Yêu cầu|Yêu cầu chung với báo giá|—" },
            Statuses: new[] { "Nháp|Đang soạn, chưa mời|**Phát hành RFQ**", "Đang nhận báo giá|Đã mời, nhà cung cấp nộp báo giá trên cổng|**Mở báo giá** khi hết hạn hoặc khi mọi nhà cung cấp đã nộp; có thể **Gia hạn** (nêu lý do)", "Đã mở báo giá – đang đánh giá|Giá chào đã công khai|**Đánh giá kỹ thuật**, **So sánh & xếp hạng**, đề xuất nhà cung cấp", "Chờ duyệt kết quả|Đã đề xuất nhà cung cấp, chờ Giám đốc|Giám đốc **Duyệt** hoặc **Trả lại**", "Đã chọn NCC|Có nhà cung cấp trúng|Lập đơn hàng, **Thông báo KQ**", "Đã hủy|Hủy RFQ kèm lý do|—" },
            Rules: new[] { "Báo giá **niêm phong** (🔒) đến khi bấm **Mở báo giá**; sau khi mở không nhập / sửa báo giá được nữa.", "Cần tối thiểu **3 báo giá hợp lệ** (đủ dòng, đạt kỹ thuật); ít hơn thì kết quả **bắt buộc trình Giám đốc** kèm lý do.", "Mời ít hơn 3 nhà cung cấp, hoặc thời gian chuẩn bị báo giá ngắn hơn quy định: bị chặn hoặc cảnh báo (tùy cài đặt Thiết lập → Mốc thời gian theo luật)." },
            Example: new[] { "Từ gói đã duyệt, bấm **Lập hồ sơ chào giá cạnh tranh**; chọn 4 nhà cung cấp, hạn nộp sau 7 ngày làm việc.", "Bấm **Phát hành RFQ**; thư mời gửi tới các nhà cung cấp (xem **Thư mời**).", "Nhà cung cấp nộp báo giá trên cổng; đến hạn bấm **Mở báo giá**.", "Bấm **Đánh giá kỹ thuật** (đạt / không đạt), rồi **So sánh & xếp hạng**; chọn nhà cung cấp xếp hạng 1.", "Đủ 3 báo giá hợp lệ → duyệt; nếu không, nhập **Lý do trình duyệt** để gửi Giám đốc. Sau khi duyệt, bấm **Thông báo KQ** và lập đơn hàng." },
            Trouble: new[] { "Không mở được báo giá|Chưa hết hạn nộp và còn nhà cung cấp chưa nộp; chờ hết hạn hoặc **Gia hạn** có lý do.", "Nhà cung cấp không thấy lời mời|Lời mời chưa phát hành, hoặc nhà cung cấp không nằm trong danh sách mời / tài khoản cổng chưa được xác nhận.", "Hết hạn mà chưa đủ báo giá|Gia hạn nộp (bắt buộc nêu lý do) hoặc chuyển Giám đốc quyết định kèm lý do." }),

        ["da"] = new(
            Fields: new[] { "Từ đề nghị / Gói mua sắm|Nguồn của tờ trình|Chỉ định trong gói đã duyệt", "Nhà cung cấp được chỉ định|Chọn nhà cung cấp **đã phê duyệt**|Nhà cung cấp chưa phê duyệt không hiện", "Căn cứ chỉ định|Giá trị nhỏ, độc quyền, khẩn cấp, tương thích…|Độc quyền / khẩn cấp / tương thích: **bắt buộc đính kèm tài liệu chứng minh** trước khi trình", "Thuyết minh|Giải trình lý do chỉ định|Cần cụ thể (ví dụ nhà phân phối độc quyền của hãng X)", "Ngày thương thảo / Nội dung thương thảo|Biên bản thương thảo|—", "Thời gian giao (ngày), Điều khoản thanh toán, Bảo hành|Thỏa thuận với nhà cung cấp|Để trống = theo điều khoản của nhà cung cấp", "Giá NCC chào / Giá thương thảo|Giá trước và sau thương thảo cho từng dòng|Tổng sau thương thảo (trước VAT) là số được kiểm tra hạn mức", "Hạn nộp báo giá, Yêu cầu đối với báo giá|Nếu yêu cầu nhà cung cấp báo giá qua cổng|—" },
            Statuses: new[] { "Nháp – đang thương thảo|Soạn tờ trình|**Lưu nháp** hoặc **Lưu & trình Giám đốc**", "Chờ Giám đốc duyệt|Đã trình|Giám đốc duyệt / trả lại", "Đã duyệt|Được phép mua|**Lập đơn hàng** từ tờ trình", "Đã hủy|Hủy|—" },
            Rules: new[] { "Giá sau thương thảo (trước VAT) tối đa **100 triệu đồng**; vượt chỉ được khi khẩn cấp (có căn cứ).", "**Cảnh báo chia nhỏ gói:** hệ thống cộng dồn các tờ trình **cùng nhà cung cấp hoặc cùng nhóm hàng trong 90 ngày**; vượt hạn mức thì cảnh báo cho Giám đốc.", "Tờ trình in được (nút In) theo mẫu có thông tin công ty ở Thiết lập → Biểu mẫu." },
            Example: new[] { "Gói “Đồ bảo hộ đội kỹ thuật (đợt 2)”: bấm **Lập hồ sơ chào giá chỉ định**.", "Chọn nhà cung cấp đã phê duyệt; căn cứ “Giá trị nhỏ, dưới hạn mức”; nhập giá NCC chào và **giá thương thảo** từng dòng.", "Tổng sau thương thảo thấp hơn giá chào 3,1% → bấm **Lưu & trình Giám đốc**.", "Giám đốc duyệt tại Chờ tôi duyệt (mục Tờ trình chỉ định thầu); buyer bấm **Lập đơn hàng**." }),

        ["tender"] = new(
            Fields: new[] { "Số gói thầu|Mã gói thầu, tự sinh (TD-năm-STT)|—", "Tên gói thầu, Giá gói thầu (trước VAT)|Lấy từ gói mua sắm|—", "Phương thức|Một giai đoạn một túi hồ sơ, hoặc hai túi (kỹ thuật trước, tài chính sau)|Hai túi: mở hồ sơ tài chính sau khi chấm kỹ thuật", "Hợp đồng khung|Đặt hàng nhiều đợt|Ký xong có thể đặt theo đợt", "Đấu thầu quốc tế|Có nhà thầu nước ngoài|Thời gian chuẩn bị HSDT dài hơn (35 ngày)", "Cho phép liên danh / Thầu phụ tối đa (%)|Điều kiện nhà thầu|Hệ thống cảnh báo cơ cấu liên danh / thầu phụ", "Ưu đãi trong nước (%)|Cộng thêm vào giá xếp hạng của nhà thầu không thuộc đối tượng ưu đãi|Theo tỷ lệ quy định hiện hành", "Yêu cầu kỹ thuật / Tiêu chí năng lực, kinh nghiệm / Điều kiện hợp đồng|Nội dung HSMT|Chèn từ bộ tiêu chí HSDT; yêu cầu năng lực có cấu trúc khai ở bước riêng", "Phương pháp đánh giá, Điểm kỹ thuật tối thiểu, Trọng số kỹ thuật / giá (%)|Cách chấm|Ví dụ giá đánh giá thấp nhất trong các HSDT đạt kỹ thuật", "Bảo đảm dự thầu (đ)|Số tiền bảo lãnh dự thầu|Thường 1–3% giá gói thầu", "Hiệu lực HSDT (ngày), Bảo đảm thực hiện HĐ (%)|Thời hạn hiệu lực và bảo đảm hợp đồng|—", "Ngày phát hành HSMT, Thời điểm đóng thầu, Thời điểm mở thầu|Mốc thời gian|Kiểm tra theo Mốc thời gian theo luật khi trình duyệt" },
            Statuses: new[] { "Nháp – lập KH & HSMT|Đang soạn kế hoạch và HSMT|**Trình duyệt** (hệ thống kiểm tra mốc thời gian)", "Chờ duyệt KH & HSMT|Đã trình Giám đốc|Giám đốc **Duyệt & phát hành** hoặc **Trả lại**", "Đang mời thầu|Đã phát hành, nhà cung cấp nhận HSMT, hỏi đáp, nộp HSDT|Đến giờ **Mở thầu**", "Đã mở thầu – đang đánh giá|Chấm hợp lệ → năng lực → kỹ thuật → giá|Đàm phán, thẩm định, đề xuất kết quả", "Chờ duyệt kết quả|Đã có báo cáo thẩm định|Giám đốc duyệt kết quả", "Đã có kết quả|Công bố kết quả, đếm thời hạn kiến nghị|Ký hợp đồng sau thời hạn kiến nghị", "Đã ký hợp đồng|Có hợp đồng|Thực hiện hợp đồng", "Đã hủy|Hủy thầu kèm lý do|—" },
            Rules: new[] { "**Mốc thời gian theo luật** (mặc định theo Điều 45 Luật Đấu thầu 22/2023/QH15): chuẩn bị HSDT tối thiểu **18 ngày** (trong nước) / **35 ngày** (quốc tế); gói quy mô nhỏ **9 / 18 ngày**; sửa đổi HSMT trước đóng thầu tối thiểu **10 ngày** (gói nhỏ: 3 ngày làm việc).", "Gói quy mô nhỏ: xây lắp / hỗn hợp ≤ **20 tỷ**; hàng hóa, phi tư vấn ≤ **10 tỷ** (Quản trị chỉnh được).", "Không đạt mốc: nút **Trình duyệt** bị chặn (hoặc chỉ cảnh báo nếu Quản trị bỏ chọn “Chặn thao tác vi phạm”).", "Thẩm định bắt buộc: Giám đốc giao thẩm định và phải có **báo cáo thẩm định** trước khi duyệt kết quả.", "Kết luận đánh giá khác đề xuất tự động của hệ thống **phải có giải trình**." },
            Example: new[] { "Gói “Dịch vụ bảo vệ và vệ sinh 2027–2028”: bấm **Lập HSMT / HSYC** từ gói; chọn một giai đoạn một túi hồ sơ, đóng thầu 22/12/2026 09:00, tổ chuyên gia 3 người.", "Bấm **Lưu**, rồi **Trình duyệt**. Nếu thời gian chuẩn bị ngắn hơn quy định, hệ thống báo chặn và ghi rõ số ngày còn thiếu.", "Giám đốc vào Chờ tôi duyệt → **Duyệt & phát hành**.", "Nhà cung cấp nộp HSDT trên cổng. Đến giờ đóng thầu, buyer **Mở thầu** và tổ chuyên gia lần lượt đánh giá." },
            Trouble: new[] { "Trình duyệt bị chặn vì mốc thời gian|Dời **thời điểm đóng thầu** ra xa hơn số ngày tối thiểu, hoặc nhờ Quản trị chỉnh Mốc thời gian theo luật nếu quy định đã đổi.", "Không phát hành được HSMT|HSMT còn nháp hoặc chưa được Giám đốc duyệt; kiểm tra trạng thái.", "Nhà thầu không thấy gói|Gói chưa ở trạng thái Đang mời thầu hoặc nhà cung cấp chưa có tài khoản cổng được xác nhận." }),

        ["adv"] = new(
            Fields: new[] { "RFI / RFP – Loại|Khảo sát thông tin hoặc mời đề xuất|Chọn khi tạo", "Bối cảnh / mục tiêu|Mô tả|—", "Hạn phản hồi|Hạn trả lời của nhà cung cấp|—", "Đấu giá – Giá khởi điểm (trần), Bước giá tối thiểu|Giá cao nhất được chào và mức giảm tối thiểu mỗi lần|Giá chào phải thấp hơn giá hiện tại ít nhất một bước", "Đấu giá – Gia hạn khi có giá chào trong … phút cuối, gia hạn mỗi lần (phút), số lần tối đa|Chống đặt giá phút chót|Phiên tự gia hạn", "Cho NCC thấy giá tốt nhất hiện tại|Bật / tắt|Mặc định chỉ thấy hạng và giá của mình", "Sơ tuyển – Hạn nộp, Hiệu lực kết quả (tháng), Điểm tối thiểu để đạt|Điều kiện sơ tuyển|Kết quả dùng để đánh dấu “đạt sơ tuyển” khi mời chào giá" },
            Statuses: new[] { "RFI / RFP: Nháp → Đang nhận phản hồi → Đã đóng – đang đánh giá → Đã chuyển RFQ → Hoàn tất (hoặc Đã hủy)|Chuyển RFQ từ danh sách rút gọn|Mời đúng nhà cung cấp đã chọn", "Đấu giá: Nháp → Đã mở phiên → Đã kết thúc → Đã chọn NCC (hoặc Đã hủy)|Chọn nhà cung cấp trúng ghi nhận tiết kiệm|Tiết kiệm = giá khởi điểm − giá trúng", "Sơ tuyển: Nháp → Đang nhận hồ sơ → Đang đánh giá → Chờ Giám đốc duyệt kết quả → Đã có kết quả (hoặc Đã hủy)|Kết quả có hiệu lực theo số tháng|Hết hiệu lực thì sơ tuyển lại" },
            Rules: new[] { "Đấu giá mời tối thiểu **2** nhà cung cấp.", "Trong phiên chỉ thấy hạng và giá của mình (trừ khi bật cho thấy giá tốt nhất).", "RFP: điểm từng câu 0–10, tổng quy về thang 100 theo trọng số." }),

        ["contract-create"] = new(
            Shots: new[] { P("contracts", "Danh sách hợp đồng"), Pm("contract-details", "Chi tiết hợp đồng", "Quyết toán & thanh lý – đóng hợp đồng đúng trình tự", "Điều khoản, nghĩa vụ & KPI – điều khoản chuẩn, nghĩa vụ hai bên, KPI / SLA", "Điều chỉnh giá – theo chỉ số công bố từng kỳ", "Hoàn thành – nghiệm thu bàn giao xong (cạnh nút Chấm dứt)") },
            Fields: new[] { "Số hợp đồng|Mã hợp đồng, tự sinh (HD-năm-STT)|—", "Gói thầu / Nhà cung cấp|Nhà thầu trúng thầu và giá trúng thầu (trước VAT, đã trừ giảm giá)|Lấy từ kết quả", "Hợp đồng khung|Đặt hàng nhiều đợt sau khi ký|Không khung: ký xong tạo đơn mua hàng nháp cho toàn bộ hợp đồng", "Giá trị HĐ (trước VAT), VAT (%)|Giá trị hợp đồng|Khớp giá trúng thầu", "Ngày ký, Hiệu lực từ – đến|Thời hạn hợp đồng|Hiệu lực đến sau hiệu lực từ", "Bảo đảm thực hiện (đ), Số bảo lãnh, Hiệu lực đến|Bảo lãnh của nhà thầu|Tối thiểu % giá hợp đồng theo HSMT", "Điều khoản thanh toán, Điều khoản khác|Nội dung hợp đồng|Chèn từ điều khoản chuẩn", "Phạt chậm giao (%/ngày), Mức phạt tối đa (%)|Tự trừ khi thanh toán|Ví dụ 0,1%/ngày, tối đa 10%", "Giữ lại mỗi đợt (%), Giữ lại tối đa (% giá trị HĐ)|Tiền giữ bảo hành|Ví dụ 5%", "Bắt đầu thu hồi tạm ứng / Thu hồi hết (% lũy kế)|Lộ trình thu hồi tạm ứng|Ví dụ từ 20% đến 80%", "Hết hạn bảo hành|Ngày kết thúc bảo hành|Dùng để hoàn trả tiền giữ lại", "Báo trước hết hạn (ngày), Quyết định khi hết hạn|Nhắc gia hạn|Vào Sổ gia hạn", "Ngoại tệ, Giá trị ngoại tệ, Tỷ giá khi ký|Hợp đồng ngoại tệ|Giá trị HĐ luôn quy VND" },
            Statuses: new[] { "Đang thực hiện|Hợp đồng có hiệu lực|Thanh toán, nghiệm thu, phụ lục", "Đã hoàn thành|Nghiệm thu bàn giao xong|Quyết toán và thanh lý", "Đã thanh lý|Đã quyết toán, hoàn trả giữ lại, giải tỏa bảo lãnh|Đóng hồ sơ lưu trữ", "Đã chấm dứt|Chấm dứt trước hạn|—" },
            Rules: new[] { "Phụ lục: thêm giá trị hoặc gia hạn, **chờ Giám đốc duyệt** mới có hiệu lực.", "Điều khoản chuẩn: sửa nội dung bị đánh dấu khác bản chuẩn phải nêu lý do; điều khoản rủi ro cao cần pháp chế xem xét.", "Hợp đồng sắp hết hạn vào **Sổ gia hạn** đúng ngày báo trước (đặt riêng từng hợp đồng)." },
            Trouble: new[] { "Không thấy nhà thầu để ký|Kết quả đấu thầu chưa được duyệt / hết thời hạn kiến nghị; kiểm tra trạng thái gói thầu.", "Giá trị hợp đồng khác giá trúng thầu|Nhập lại đúng giá trúng (trước VAT, đã trừ giảm giá) hoặc dùng phụ lục sau khi ký." }),

        ["acceptance"] = new(
            Fields: new[] { "Số biên bản|Mã biên bản nghiệm thu|—", "Đợt nghiệm thu, Ngày nghiệm thu|Kỳ nghiệm thu|—", "Khối lượng từng dòng BOQ|Khối lượng nghiệm thu kỳ này|Không vượt khối lượng còn lại của hợp đồng", "Giá trị nghiệm thu (trước VAT)|Tổng giá trị kỳ này|Tự tính theo đơn giá hợp đồng" },
            Statuses: new[] { "Nháp|Đang lập|**Xác nhận**", "Đã xác nhận|Giám đốc / người có thẩm quyền xác nhận|Làm căn cứ đề nghị thanh toán theo khối lượng", "Đã hủy|Hủy biên bản|—" },
            Rules: new[] { "Khối lượng nghiệm thu **không vượt** khối lượng hợp đồng còn lại.", "Giá điều chỉnh theo chỉ số: nhập chỉ số công bố từng kỳ; phần tăng đề nghị thanh toán, phần giảm trừ khi quyết toán." }),

        ["settle"] = new(
            Statuses: new[] { "Chờ duyệt|Quyết toán đã lập|Giám đốc duyệt (ký xác nhận)", "Đã duyệt|Hệ thống lập đề nghị thanh toán phần còn lại|Chi; hoàn trả giữ lại khi hết bảo hành", "Trả lại|Giám đốc trả lại|Sửa và lập lại" },
            Rules: new[] { "Số còn phải trả = giá trị nghiệm thu + điều chỉnh giá − phạt − giảm trừ − đã chi.", "Chưa lập được quyết toán khi còn đề nghị thanh toán chờ chi hoặc điều chỉnh giá chờ duyệt.", "Hoàn trả giữ lại chỉ lập được khi hết hạn bảo hành, hoặc nhà thầu nộp **bảo lãnh bảo hành** đủ giá trị thay thế.", "**Thanh lý** cần đủ: quyết toán đã duyệt, không còn đề nghị chờ chi, đã thu hồi hết tạm ứng, đã hoàn trả giữ lại, đã giải tỏa bảo lãnh." }),

        ["po"] = new(
            Shots: new[] { P("purchase-orders", "Danh sách đơn hàng"), Pm("po-details", "Chi tiết đơn hàng", "In đơn hàng – bản in theo mẫu của công ty", "Hủy PO – nêu lý do") },
            Fields: new[] { "Số PO|Mã đơn, tự sinh (PO-năm-STT)|—", "Nhà cung cấp|Nhà cung cấp **đã phê duyệt**|Mua trực tiếp: cùng nhà cung cấp với PO tham chiếu", "Từ RFQ / đề nghị / tờ trình / hợp đồng / gói|Nguồn của đơn|Tự điền khi lập từ chứng từ nguồn", "Hình thức|Mua trực tiếp, chỉ định, chào hàng, đấu thầu|Theo nguồn", "PO tham chiếu, Lý do vượt giá tham chiếu|Mua sắm trực tiếp: đơn giá tối đa bằng PO tham chiếu|Chỉ nhập lý do khi có dòng giá cao hơn → đơn phải trình Giám đốc", "Lý do vượt giá trần tiêu chuẩn|Dòng giá vượt giá trần bảng giá tiêu chuẩn|Đơn phải trình Giám đốc", "Loại đơn hàng|Phân loại đơn (danh mục)|—", "Ngày đặt hàng, Ngày giao hàng, Địa điểm giao hàng|Thông tin giao nhận|Địa chỉ mặc định: Kho công ty", "Điều khoản thanh toán|Chọn hoặc nhập|Để trống = theo điều khoản của nhà cung cấp", "VAT (%), Cộng tiền hàng, Thuế GTGT, Tổng giá trị|Giá trị đơn|Tự tính", "Ghi chú / điều khoản khác|Điều kiện bổ sung|—", "NCC xác nhận lúc, NCC cam kết giao, NCC từ chối lúc, Phản hồi của NCC|Nhà cung cấp phản hồi trên cổng|Hiển thị sau khi gửi" },
            Statuses: new[] { "Nháp|Đang soạn|**Lưu & trình duyệt**", "Chờ Giám đốc duyệt|Đơn vượt ngưỡng hoặc vượt giá|Giám đốc duyệt", "Đã duyệt|Được phép gửi|**Gửi nhà cung cấp**", "Đã gửi NCC|Nhà cung cấp xem trên cổng, xác nhận / cam kết ngày giao|Nhận hàng", "Nhận một phần|Đã nhận một phần|Nhận tiếp", "Đã nhận đủ|Nhận đủ số lượng|Hóa đơn, thanh toán", "Đã hủy|Hủy đơn|—" },
            Rules: new[] { "Đơn có **tổng giá trị vượt 100.000.000 đ** phải được Giám đốc duyệt trước khi gửi nhà cung cấp (cấu hình mặc định; hạn mức riêng theo phòng ban ở Ma trận phê duyệt).", "Đơn có giá vượt **giá trần** bảng giá tiêu chuẩn hoặc vượt giá PO tham chiếu: bắt buộc nêu lý do và trình Giám đốc.", "Mua sắm trực tiếp: tổng khối lượng mua thêm ≤ 130% PO tham chiếu, đặt trong 12 tháng.", "Đơn lập từ hợp đồng khung dùng đơn giá đã chọn, không chào giá lại." },
            Trouble: new[] { "Không gửi được nhà cung cấp|Đơn chưa được duyệt hoặc đang chờ Giám đốc; xem trạng thái.", "Báo vượt giá trần|Giảm đơn giá về trong bảng giá tiêu chuẩn hoặc nhập **Lý do vượt giá trần** để trình Giám đốc.", "Nhà cung cấp từ chối đơn|Xem **Phản hồi của NCC**; thương lượng lại, sửa đơn hoặc hủy và chọn nhà cung cấp khác." }),

        ["grn"] = new(
            Fields: new[] { "Số phiếu nhận|Mã phiếu, tự sinh (GRN-năm-STT)|—", "Đơn mua hàng|PO được nhận|Chỉ đơn đã gửi nhà cung cấp", "Ngày nhận|Ngày hàng về|Mặc định hôm nay", "Số phiếu giao hàng NCC|Số phiếu giao của nhà cung cấp|Dùng để đối chiếu", "SL đặt / Đã nhận / Còn lại|Số liệu của PO|Tự tính", "SL đạt (nhập kho)|Số lượng đạt|Không vượt số còn lại", "SL không đạt (trả lại)|Số lượng lỗi|Phải ghi lý do ở cột Ghi chú", "Ghi chú / Lý do không đạt|Mô tả lỗi|Bắt buộc khi có SL không đạt" },
            Rules: new[] { "SL đạt + SL không đạt không vượt số còn lại của PO.", "Hàng không đạt không nhập kho và không tính vào số đã nhận; nhà cung cấp phải giao bù.", "Phiếu đủ số lượng đặt thì PO chuyển **Đã nhận đủ**; thiếu thì **Nhận một phần**.", "Mặt hàng được theo dõi tồn kho: tồn tăng theo SL đạt." },
            Trouble: new[] { "Không thấy PO để nhận|PO chưa ở trạng thái Đã gửi NCC hoặc đã nhận đủ.", "Nhận nhầm số lượng|Chưa có hóa đơn đối chiếu: nhờ quản trị hủy phiếu và lập lại; đã có đối chiếu thì xử lý ngoại lệ ở hóa đơn." }),

        ["invoice"] = new(
            Shots: new[] { Pm("invoice-details", "Hóa đơn và kết quả đối chiếu ba bên", "Đối chiếu lại – sau khi nhận thêm hàng hoặc sửa phiếu", "Từ chối hóa đơn – nêu lý do") },
            Fields: new[] { "Số chứng từ|Mã nội bộ, tự sinh (HDV-năm-STT)|—", "Ký hiệu, Số hóa đơn, Ngày hóa đơn|Thông tin trên hóa đơn|Số + ký hiệu + nhà cung cấp không được trùng hóa đơn đã nhập", "File hóa đơn điện tử (pdf / xml)|Tệp đính kèm; XML tự điền các trường|Chữ ký số **không** được xác thực", "Thuế GTGT trên hóa đơn|Để trống = theo VAT của PO|Lệch với PO thì đối chiếu sẽ báo", "Hạn thanh toán|Ngày đến hạn|Dùng để nhắc hóa đơn sắp đến hạn", "Kết quả đối chiếu|Khớp / lệch số lượng, giá, thuế|Hệ thống tự ghi", "Lý do chấp nhận / từ chối|Ý kiến xử lý ngoại lệ|Bắt buộc khi chấp nhận lệch hoặc từ chối", "NCC gửi qua cổng|Hóa đơn do nhà cung cấp gửi|Kế toán đối chiếu" },
            Statuses: new[] { "Chờ đối chiếu|Vừa nhập|Hệ thống đối chiếu PO – phiếu nhận – hóa đơn", "Khớp 3 bên – chờ đề nghị thanh toán|Khớp|**Lập đề nghị thanh toán**", "Lệch – chờ xử lý|Có chênh lệch|Chỉnh, từ chối hoặc **chấp nhận có lý do**", "Đã đề nghị thanh toán|Đã có đề nghị|Duyệt và chi", "Đã thanh toán|Đã chi|—", "Từ chối|Hóa đơn bị từ chối kèm lý do|Nhà cung cấp phát hành lại" },
            Rules: new[] { "Kiểm tra **mã số thuế** người bán: độ dài và chữ số kiểm tra.", "**Chống trùng** hóa đơn (cùng nhà cung cấp, ký hiệu, số).", "Ghép dòng hóa đơn với dòng PO; đối chiếu số lượng với phiếu nhận hàng và đơn giá với PO.", "Chỉ hóa đơn **Khớp 3 bên** (hoặc đã chấp nhận ngoại lệ) mới được lập đề nghị thanh toán." },
            Example: new[] { "Đăng nhập **ketoan.tt**; mở PO đã nhận đủ → **Tạo hóa đơn**.", "Tải lên file XML hóa đơn điện tử: ký hiệu, số, ngày, dòng hàng, thuế được điền sẵn.", "Bấm lưu: hệ thống kiểm tra MST, trùng hóa đơn và đối chiếu ba bên.", "Nếu **Khớp** → bấm lập đề nghị thanh toán; nếu **Lệch** → đọc **Kết quả đối chiếu**, chọn chấp nhận (có lý do) hoặc từ chối." },
            Trouble: new[] { "Báo hóa đơn trùng|Hóa đơn đã nhập trước đó; mở hóa đơn cũ thay vì nhập lại.", "Báo sai mã số thuế|Mã số thuế người bán không hợp lệ; kiểm tra với nhà cung cấp.", "Hóa đơn lệch giá / thuế|Xem chi tiết dòng lệch; yêu cầu nhà cung cấp phát hành lại hoặc chấp nhận ngoại lệ có lý do." }),

        ["pay"] = new(
            Fields: new[] { "Số đề nghị|Mã đề nghị thanh toán, tự sinh (TT-năm-STT)|—", "Loại|Tạm ứng hợp đồng; theo hóa đơn; theo đợt hợp đồng; theo khối lượng nghiệm thu; hoàn trả tiền giữ lại; quyết toán; điều chỉnh giá|Chọn đúng căn cứ", "Số tiền đề nghị|Giá trị theo căn cứ|—", "Phạt chậm giao|Tự trừ theo hợp đồng|Phạt/ngày × số ngày trễ, tối đa theo hợp đồng", "Khấu trừ tạm ứng|Thu hồi tạm ứng theo lộ trình|Từ % lũy kế bắt đầu đến thu hồi hết", "Giữ lại bảo hành|Tiền giữ lại mỗi đợt|Tối đa % giá trị hợp đồng", "Thực chi|Số tiền thực chuyển|= Số tiền đề nghị − Phạt − Khấu trừ tạm ứng − Giữ lại", "Diễn giải|Nội dung|—", "Ngày chi, Số UNC / chứng từ chi|Thông tin ghi nhận chi|Bắt buộc khi **Ghi nhận đã chi**", "Ngân hàng NCC|Tài khoản nhận|Thiếu thì không xuất được file chi lô" },
            Statuses: new[] { "Chờ duyệt|Đã lập|Giám đốc **Duyệt chi** hoặc **Từ chối** (ý kiến bắt buộc)", "Đã duyệt – chờ chi|Được phép chi|Kế toán chi và **Ghi nhận đã chi** (hoặc xuất file ngân hàng theo lô)", "Đã chi|Đã ghi nhận chi|—", "Từ chối|Bị từ chối kèm lý do|Lập lại nếu cần" },
            Rules: new[] { "**Thực chi** được hệ thống tính tự động từ các khoản trừ theo hợp đồng.", "Chi theo lô: file có nội dung chuyển khoản **không dấu, tối đa 140 ký tự**; nhà cung cấp thiếu số tài khoản được liệt kê riêng.", "Sau khi ngân hàng chi, **ghi nhận đã chi theo lô** với số chứng từ chung." },
            Example: new[] { "Hóa đơn **Khớp 3 bên** → bấm **Lập đề nghị thanh toán** (loại: Thanh toán theo hóa đơn).", "Giám đốc vào **Chờ tôi duyệt** (hoặc mở đề nghị) → nhập mật khẩu ký → **Duyệt chi**.", "Kế toán vào **Chi theo lô ngân hàng**, tích các đề nghị đã duyệt, bấm **xuất CSV / Excel**, nạp vào ngân hàng điện tử.", "Sau khi ngân hàng chi, nhập **Ngày chi**, **Số UNC** → **Ghi nhận đã chi**; trạng thái **Đã chi**." },
            Trouble: new[] { "Không lập được đề nghị từ hóa đơn|Hóa đơn chưa khớp 3 bên: xử lý ngoại lệ trước.", "Thực chi thấp hơn số đề nghị|Do trừ phạt chậm giao, thu hồi tạm ứng hoặc giữ lại bảo hành; xem các dòng khấu trừ trong chi tiết.", "File chi lô thiếu nhà cung cấp|Nhà cung cấp chưa có số tài khoản: bổ sung ở hồ sơ nhà cung cấp rồi xuất lại." }),

        ["vendor"] = new(
            Fields: new[] { "Mã / Tên, Mã số thuế, Địa chỉ, Điện thoại, Người liên hệ|Thông tin định danh|Mã số thuế đúng định dạng", "Tài khoản, Thanh toán|Tài khoản ngân hàng, điều khoản thanh toán mặc định|Cần để chi theo lô", "Lĩnh vực kinh doanh, Nhóm hàng cung cấp|Phạm vi cung cấp|Dùng để gợi ý mời báo giá", "Trạng thái|Chờ thẩm định / Đã phê duyệt / Tạm ngưng / Danh sách đen|Chỉ nhà cung cấp **Đã phê duyệt** được mời và đặt hàng", "Ghi chú thẩm định / lý do|Giải thích khi đổi trạng thái|Bắt buộc khi tạm ngưng / đưa vào danh sách đen", "Hồ sơ pháp lý & năng lực|Loại, số hiệu, hiệu lực đến, cấp bởi, trạng thái|Chờ xác minh / Đã xác minh / Không chấp nhận", "Tài khoản cổng NCC|Chờ xác nhận / Hoạt động / Tạm khóa / Đã khóa|Xác nhận, khóa, mở khóa ở trang chi tiết" },
            Statuses: new[] { "Chờ thẩm định|Mới đăng ký|Mua hàng thẩm định hồ sơ → Đã phê duyệt", "Đã phê duyệt|Được mời báo giá, đặt hàng|—", "Tạm ngưng|Không được mời mới|Mở lại khi đủ điều kiện", "Danh sách đen|Bị loại|—" },
            Rules: new[] { "Loại hồ sơ pháp lý: giấy chứng nhận đăng ký doanh nghiệp; giấy phép / chứng chỉ hành nghề; chứng chỉ ISO / chất lượng; ủy quyền của hãng; báo cáo tài chính; hồ sơ năng lực / hợp đồng tương tự; chứng nhận môi trường; an toàn lao động – trách nhiệm xã hội; khác.", "Hồ sơ sắp hết hiệu lực được cảnh báo trước **30 ngày** (cấu hình ở Thiết lập → Cảnh báo)." }),

        ["price"] = new(
            Fields: new[] { "Nguồn giá|Khảo sát, niêm yết, công bố, trúng thầu, PO thực tế|—", "Mặt hàng, Nhà cung cấp, Tiền tệ, Đơn giá|Bản ghi giá|Đơn giá vật tư / thi công kèm thuế", "Số bảng giá, Tên bảng giá, Hiệu lực từ – đến, Căn cứ xây dựng giá|Bảng giá tiêu chuẩn|Có **giá trần** từng mặt hàng" },
            Statuses: new[] { "Nháp → Chờ Giám đốc duyệt → Đang hiệu lực / đã duyệt (hoặc Trả lại)|Bảng giá tiêu chuẩn|PO vượt giá trần phải nêu lý do" }),

        ["stock"] = new(
            Fields: new[] { "Theo dõi tồn kho|Bật cho mặt hàng cần quản lý|—", "Điểm đặt hàng lại|Mức tồn kích hoạt cảnh báo|—", "Tồn an toàn|Mức tồn tối thiểu|Dưới mức này tô màu cảnh báo", "Lô đặt|Số lượng đặt mỗi lần|Dùng khi lập đề nghị bổ sung" },
            Rules: new[] { "Tồn tăng khi **nhận hàng**; xuất kho và điều chỉnh kiểm kê ghi riêng.", "Dự báo dùng 3 tháng gần nhất, tự chọn phương pháp sai số thấp nhất; **không** tính mùa vụ hay kế hoạch dự án." }),

        ["portal-start"] = new(
            Fields: new[] { "Email|Tài khoản đăng nhập cổng|Khác tài khoản nội bộ", "Mật khẩu|Mật khẩu cổng|Mật khẩu mẫu Abc@123 cho tài khoản dùng thử ncc1…ncc4@ncc-mau.vn", "Hồ sơ pháp lý|Giấy phép, chứng nhận, báo cáo tài chính…|Bộ phận mua hàng xác minh; sắp hết hạn có cảnh báo", "Chỉ tiêu tài chính|Doanh thu, lợi nhuận, tổng tài sản, vốn chủ sở hữu, nợ phải trả|Chỉ tính vào điểm rủi ro sau khi được xác minh" },
            Rules: new[] { "Tài khoản cổng cần được bộ phận mua hàng **xác nhận** trước khi dùng đầy đủ.", "Cổng chưa áp dụng 2FA." }),

        ["portal-bid"] = new(
            Rules: new[] { "Báo giá và HSDT **niêm phong** đến giờ mở.", "Nộp quá hạn không được; liên hệ bộ phận mua hàng nếu cần gia hạn.", "Báo giá RFQ cần đủ dòng hàng được yêu cầu mới hợp lệ." },
            Trouble: new[] { "Không thấy lời mời|Tài khoản chưa được xác nhận hoặc bạn không nằm trong danh sách mời.", "Nút nộp bị khóa|Đã quá hạn hoặc phiên đã đóng." }),

        ["report"] = new(
            Rules: new[] { "Báo cáo xuất Excel dùng cùng bộ xuất kiểu số / ngày như mọi bảng.", "Báo cáo động lưu cấu hình để mở lại; chỉ thấy dữ liệu theo quyền của bạn." }),

        ["analytics"] = new(
            Fields: new[] { "Phân loại ABC|Nhóm A chiếm phần lớn chi tiêu, C là phần đuôi|Tập trung đàm phán nhóm A", "HHI|Chỉ số tập trung nhà cung cấp|Cao = phụ thuộc ít nhà cung cấp", "Đuôi chi tiêu|Nhiều khoản nhỏ rải rác|Cơ hội gom mua", "Chi ngoài hợp đồng|Chi không theo hợp đồng|Cơ hội đưa vào hợp đồng khung" },
            Statuses: new[] { "Ghi nhận (chưa xác nhận)|Khoản tiết kiệm vừa sinh|Kế toán xác nhận đường cơ sở", "Đã xác nhận (Kế toán)|Được tính vào số liệu lãnh đạo|Gói hoàn tất → Đã thực hiện", "Đã thực hiện|Tiết kiệm theo chi thực tế|—", "Loại bỏ|Không có căn cứ|—" }),

        ["users"] = new(
            Fields: new[] { "Tên đăng nhập, Họ tên, Email|Định danh người dùng|Email dùng cho thông báo", "Vai trò|Người đề nghị, Trưởng bộ phận, Ban Giám đốc, Nhân viên mua hàng, Kế toán, Quản trị|Quyết định menu và quyền", "Phòng ban|Phòng của người dùng|Quyết định phạm vi đề nghị / duyệt", "Mật khẩu|Để trống nếu không đổi|Khi tạo mới bắt buộc", "Đặt lại 2FA|Dùng khi người dùng mất điện thoại|Chỉ Quản trị" },
            Trouble: new[] { "Người dùng quên mật khẩu|Mở người dùng → nhập mật khẩu mới.", "Người dùng bị khóa|Mở khóa ở trang Phân quyền người dùng." }),

        ["matrix"] = new(
            Fields: new[] { "Loại hạn mức|Hạn mức duyệt cho đề nghị / đơn hàng…|—", "Phạm vi|Mặc định toàn công ty hoặc riêng từng phòng ban|Thứ tự áp dụng: phòng ban → mặc định công ty → cấu hình hệ thống (appsettings)", "Hạn mức (đ)|Vượt hạn mức thì lên cấp cao hơn|Bỏ để quay về mặc định", "Ủy quyền: Người ủy quyền, Người nhận, Từ ngày, Đến ngày, Lý do|Duyệt thay khi vắng|Thu hồi bất kỳ lúc nào" }),

        ["catalog"] = new(
            Rules: new[] { "Danh mục đang được dùng chỉ **ẩn** được, không xóa, để giữ lịch sử.", "Lĩnh vực mua sắm theo luật chỉ gồm Hàng hóa, Xây lắp, Dịch vụ tư vấn, Dịch vụ phi tư vấn, Hỗn hợp; loại hàng cụ thể thuộc **nhóm hàng**." }),

        ["integ"] = new(
            Rules: new[] { "Webhook chỉ nhận địa chỉ **https**; mỗi sự kiện gửi một JSON ký **HMAC-SHA256**; gửi lại khi lỗi và **tạm ngưng sau 10 lần lỗi liên tiếp**.", "Khóa ký hiển thị **một lần** khi tạo; mất thì tạo lại.", "Zalo OA: gắn tên đăng nhập với Zalo user id; Teams: webhook Workflows." }),
    };

    private static IReadOnlyList<GuideChapter> Build()
    {
        var chapters = Base.Select(c => c with { Sections = c.Sections.Select(Apply).ToArray() }).ToList();

        void Add(string chapter, params GuideSection[] sections)
        {
            var i = chapters.FindIndex(c => c.Key == chapter);
            chapters[i] = chapters[i] with { Sections = chapters[i].Sections.Concat(sections.Select(Apply)).ToArray() };
        }
        Add("source", SourceMore());
        Add("contract", ContractMore());
        Add("order", OrderMore());
        Add("vendors", VendorsMore());
        Add("admin", AdminSections());
        chapters.Insert(chapters.FindIndex(c => c.Key == "faq"), Recipes());
        chapters.Insert(chapters.FindIndex(c => c.Key == "recipes"), Controls());
        chapters.Insert(chapters.FindIndex(c => c.Key == "recipes"), Returns());
        chapters.Insert(chapters.FindIndex(c => c.Key == "recipes"), FinanceClose());
        chapters.Insert(chapters.FindIndex(c => c.Key == "recipes"), Collab());
        chapters.Insert(chapters.FindIndex(c => c.Key == "recipes"), PrivacySignature());
        chapters.Insert(chapters.FindIndex(c => c.Key == "recipes"), StrategyTools());
        chapters.Insert(chapters.FindIndex(c => c.Key == "recipes"), GoLive());
        chapters.Insert(chapters.FindIndex(c => c.Key == "recipes"), Holding());
        chapters.Insert(1, Overview());
        return chapters;
    }

    private static GuideSection Apply(GuideSection s)
    {
        if (!Extras.TryGetValue(s.Key, out var e)) return s;
        return s with
        {
            Fields = e.Fields ?? s.Fields, Statuses = e.Statuses ?? s.Statuses, Rules = e.Rules ?? s.Rules, Example = e.Example ?? s.Example, Trouble = e.Trouble ?? s.Trouble,
            Shots = e.Shots ?? s.Shots,
        };
    }

    private static GuideChapter Overview() => new("overview", "Tổng quan quy trình và quy tắc hệ thống", "network",
        "Bức tranh toàn cảnh từ nhu cầu đến thanh toán: ai làm gì, ngưỡng nào áp dụng, số chứng từ và trạng thái ra sao. Đọc chương này để biết mình đang ở đâu trong chuỗi.", new[]
        {
            new GuideSection("e2e", "Chuỗi nghiệp vụ từ nhu cầu đến thanh toán", "Mọi người dùng nội bộ", "Hiểu thứ tự các bước và chứng từ sinh ra ở mỗi bước.",
                new[] { "**1. Đề nghị mua hàng (PR)** – phòng ban lập → Trưởng bộ phận duyệt → (vượt 50 triệu) Ban Giám đốc duyệt.", "**2. Gói mua sắm (GM)** – bộ phận mua hàng gom các PR đã duyệt, chọn lĩnh vực, nguồn vốn, hình thức lựa chọn nhà cung cấp; đánh giá rủi ro.", "**3. KHLCNT (KH)** – trình Giám đốc duyệt kế hoạch lựa chọn nhà cung cấp cho các gói.", "**4. Lựa chọn nhà cung cấp** – theo hình thức: Mua sắm trực tiếp (PO ngay) · Chỉ định thầu (DA) · Chào hàng cạnh tranh (RFQ) · Đấu thầu rộng rãi (TD). Có thể bổ sung RFI / RFP, đấu giá ngược, sơ tuyển (ST).", "**5. Hợp đồng (HD)** – với đấu thầu / hợp đồng khung; điều khoản, nghĩa vụ, KPI, bảo lãnh.", "**6. Đơn mua hàng (PO)** – đặt hàng với nhà cung cấp; Giám đốc duyệt nếu vượt 100 triệu; gửi nhà cung cấp.", "**7. Nhận hàng (GRN)** – ghi số lượng đạt / không đạt; tồn kho tăng.", "**8. Hóa đơn (HDV)** – nhập (hoặc tải XML), kiểm tra, **đối chiếu ba bên** PO – phiếu nhận – hóa đơn.", "**9. Đề nghị thanh toán (TT)** – trừ phạt, tạm ứng, giữ lại bảo hành; Giám đốc duyệt; chi.", "**10. Nghiệm thu, quyết toán, thanh lý** – với hợp đồng xây dựng / dịch vụ theo khối lượng.", "**11. Đánh giá nhà cung cấp, báo cáo, tiết kiệm, lưu trữ hồ sơ** – khép vòng." },
                new[] { "Mỗi chứng từ nối với chứng từ trước và sau nó: từ PO bấm vào số hợp đồng, số gói, số PR để lần ngược.", "Có thể rút ngắn: mua sắm trực tiếp đi thẳng từ gói đến PO; chỉ định thầu đi từ tờ trình đến PO." },
                new[] { Pm("package-details", "Thanh tiến độ gói thể hiện chuỗi: Gom đề nghị → Đưa vào KHLCNT → Giám đốc duyệt → Lựa chọn NCC → Hoàn tất") }),
            new GuideSection("daily", "Việc hằng ngày của từng vai trò", "Mọi người dùng nội bộ", "Biết bắt đầu từ đâu mỗi sáng.",
                new[] { "**Người đề nghị:** Yêu cầu mua sắm → xem trạng thái đề nghị; lập đề nghị mới khi có nhu cầu; trả lời khi bị trả lại.", "**Trưởng bộ phận:** Chờ tôi duyệt → duyệt / trả lại đề nghị và kế hoạch phòng; ủy quyền khi vắng.", "**Nhân viên mua hàng:** Chờ xử lý → PR đã duyệt cần gom gói; RFQ sắp hết hạn; PO chờ nhận; Nguồn cung (tồn kho cần đặt, hồ sơ NCC sắp hết hạn); Tiến độ gói quá hạn.", "**Kế toán:** Hóa đơn chờ đối chiếu / lệch; đề nghị thanh toán chờ chi; chi theo lô; xác nhận đường cơ sở tiết kiệm.", "**Ban Giám đốc:** Chờ tôi duyệt (đề nghị, KHLCNT, kết quả lựa chọn, PO, thanh toán, quyết toán); Dashboard và báo cáo.", "**Quản trị:** thông báo hệ thống, sao lưu, người dùng mới, danh mục, cảnh báo, tích hợp." },
                new[] { "Chuông thông báo là điểm bắt đầu nhanh nhất: mọi việc chờ bạn đều có thông báo kèm liên kết." },
                new[] { Pm("approvals", "Hàng đợi duyệt của Ban Giám đốc: gom mọi loại chứng từ cần quyết định") }),
            new GuideSection("limits", "Các ngưỡng và quy tắc hệ thống áp dụng", "Mọi người dùng nội bộ", "Tra nhanh số liệu mặc định; Quản trị đổi được ở phần Thiết lập.",
                new[] { "Các số dưới đây là giá trị mặc định khi cài đặt; đơn vị đồng, trước VAT trừ khi ghi khác." },
                new[] { "Số liệu thực tế đang áp dụng ở đơn vị bạn có thể đã được Quản trị điều chỉnh; xem ở Thiết lập tương ứng." },
                Array.Empty<GuideShot>()) with
            {
                Fields = new[]
                {
                    "Đề nghị cần Ban Giám đốc duyệt|Tổng dự toán vượt 50.000.000|Hạn mức riêng theo phòng ban ở Ma trận phê duyệt",
                    "Đơn mua hàng cần Ban Giám đốc duyệt|Tổng giá trị vượt 100.000.000|Ma trận phê duyệt",
                    "Kiểm soát ngân sách|Cảnh báo (mặc định); từ 90% đã dùng có cảnh báo|Tắt / Cảnh báo / Chặn",
                    "Ký xác nhận khi duyệt|Bắt buộc bằng mật khẩu|Cấu hình hệ thống",
                    "Gợi ý chào hàng cạnh tranh|Dự toán ≤ 5.000.000.000|Vượt thì gợi ý đấu thầu rộng rãi",
                    "Chỉ định thầu|Giá sau thương thảo ≤ 100.000.000; vượt chỉ khi khẩn cấp|Cảnh báo chia nhỏ gói trong 90 ngày",
                    "Mua sắm trực tiếp|PO tham chiếu trong 12 tháng; khối lượng ≤ 130%|Cùng nhà cung cấp",
                    "Số nhà cung cấp mời chào giá|Tối thiểu 3|Cấu hình hệ thống",
                    "Số báo giá hợp lệ|Tối thiểu 3; ít hơn phải trình Giám đốc kèm lý do|Cấu hình hệ thống",
                    "Chào hàng cạnh tranh – thời gian báo giá|Tối thiểu 5 ngày làm việc|Mốc thời gian theo luật",
                    "Đấu thầu – chuẩn bị HSDT|18 ngày (trong nước), 35 ngày (quốc tế); gói nhỏ 9 / 18 ngày|Mốc thời gian theo luật",
                    "Sửa đổi HSMT trước đóng thầu|10 ngày; gói nhỏ 3 ngày làm việc|Mốc thời gian theo luật",
                    "Gói quy mô nhỏ|Xây lắp / hỗn hợp ≤ 20 tỷ; hàng hóa, phi tư vấn ≤ 10 tỷ|Mốc thời gian theo luật",
                    "Gói rủi ro cao|Từ 40 điểm phải nêu biện pháp kiểm soát|Chặn trình KHLCNT",
                    "Đấu giá ngược|Mời tối thiểu 2 nhà cung cấp|Phiên tự gia hạn khi có giá phút chót",
                    "Lưu trữ hồ sơ|10 năm tính từ khi đóng hồ sơ|Mốc thời gian theo luật",
                    "Cảnh báo hợp đồng / bảo lãnh sắp hết hạn|30 ngày|Thiết lập → Cảnh báo",
                    "Nhắc duyệt chứng từ chờ lâu|2 ngày, nhắc lại mỗi tuần|Thiết lập → Cảnh báo",
                },
            },
            new GuideSection("numbering", "Số chứng từ và cách đọc", "Mọi người dùng nội bộ", "Đọc số chứng từ để biết loại và năm.",
                new[] { "Mẫu mặc định **MÃ-NĂM-SỐ THỨ TỰ**, ví dụ **PR-2026-0004** là đề nghị thứ 4 của năm 2026.", "Số thứ tự **đếm lại mỗi năm** (khi mẫu có năm). Số đã cấp không đổi khi Quản trị đổi mẫu.", "Dữ liệu mẫu có tiền tố **MAU-** (ví dụ MAU-PR-2026-065) để phân biệt với chứng từ thật." },
                new[] { "Quản trị đổi mã viết tắt, mẫu số, số chữ số ở Thiết lập → Mã tự sinh." },
                Array.Empty<GuideShot>()) with
            {
                Fields = new[]
                {
                    "PR|Đề nghị mua hàng|PR-2026-0004", "GM|Gói mua sắm|GM-2026-0012", "KH|Kế hoạch lựa chọn nhà cung cấp|KH-2026-0003", "RFQ|Hồ sơ chào giá cạnh tranh|RFQ-2026-0007",
                    "DA|Hồ sơ chào giá chỉ định (tờ trình)|DA-2026-0005", "TD|Gói thầu / hồ sơ mời thầu|TD-2026-0004", "HD|Hợp đồng|HD-2026-0009", "PO|Đơn mua hàng|PO-2026-0031",
                    "GRN|Phiếu nhận hàng|GRN-2026-0022", "HDV|Hóa đơn|HDV-2026-0018", "TT|Đề nghị thanh toán|TT-2026-0015", "ST|Đợt sơ tuyển|ST-2026-0002", "BG|Bảng giá tiêu chuẩn|BG-2027-0002",
                },
            },
            new GuideSection("statuses", "Bảng trạng thái các loại chứng từ", "Mọi người dùng nội bộ", "Tra nghĩa của từng trạng thái bạn thấy trên màn hình.",
                new[] { "Trạng thái hiển thị bằng nhãn màu cạnh số chứng từ. Dưới đây là toàn bộ trạng thái theo từng loại." },
                Array.Empty<string>(), Array.Empty<GuideShot>()) with
            {
                Statuses = new[]
                {
                    "Đề nghị mua hàng|Nháp → Chờ trưởng bộ phận duyệt → Chờ Giám đốc duyệt → Đã duyệt → Đang mua hàng → Hoàn tất; hoặc Từ chối / Đã hủy|Xem mục 4.2",
                    "Kế hoạch mua sắm năm|Nháp → Chờ Giám đốc duyệt → Đã duyệt; hoặc Trả lại|—",
                    "Gói mua sắm|Nháp → Trong KHLCNT chờ duyệt → Đã duyệt – chờ lựa chọn NCC → Đang lựa chọn / thực hiện → Hoàn tất; hoặc Đã hủy|—",
                    "KHLCNT|Nháp → Chờ Giám đốc duyệt → Đã phê duyệt; hoặc Trả lại|—",
                    "Chào hàng cạnh tranh (RFQ)|Nháp → Đang nhận báo giá → Đã mở báo giá – đang đánh giá → Chờ duyệt kết quả → Đã chọn NCC; hoặc Đã hủy|—",
                    "Chỉ định thầu|Nháp – đang thương thảo → Chờ Giám đốc duyệt → Đã duyệt; hoặc Đã hủy|—",
                    "Đấu thầu|Nháp – lập KH & HSMT → Chờ duyệt KH & HSMT → Đang mời thầu → Đã mở thầu – đang đánh giá → Chờ duyệt kết quả → Đã có kết quả → Đã ký hợp đồng; hoặc Đã hủy|—",
                    "Sơ tuyển|Nháp → Đang nhận hồ sơ → Đang đánh giá → Chờ Giám đốc duyệt kết quả → Đã có kết quả; hoặc Đã hủy|—",
                    "RFI / RFP|Nháp → Đang nhận phản hồi → Đã đóng – đang đánh giá → Đã chuyển RFQ → Hoàn tất; hoặc Đã hủy|—",
                    "Đấu giá ngược|Nháp → Đã mở phiên → Đã kết thúc → Đã chọn NCC; hoặc Đã hủy|—",
                    "Hợp đồng|Đang thực hiện → Đã hoàn thành → Đã thanh lý; hoặc Đã chấm dứt|—",
                    "Phụ lục hợp đồng|Chờ Giám đốc duyệt → Đã duyệt – có hiệu lực; hoặc Không duyệt|—",
                    "Nghiệm thu khối lượng|Nháp → Đã xác nhận; hoặc Đã hủy|—",
                    "Quyết toán|Chờ duyệt → Đã duyệt; hoặc Trả lại|—",
                    "Đơn mua hàng|Nháp → Chờ Giám đốc duyệt → Đã duyệt → Đã gửi NCC → Nhận một phần → Đã nhận đủ; hoặc Đã hủy|—",
                    "Hóa đơn|Chờ đối chiếu → Khớp 3 bên – chờ đề nghị thanh toán / Lệch – chờ xử lý → Đã đề nghị thanh toán → Đã thanh toán; hoặc Từ chối|—",
                    "Thanh toán|Chờ duyệt → Đã duyệt – chờ chi → Đã chi; hoặc Từ chối|—",
                    "Nhà cung cấp|Chờ thẩm định → Đã phê duyệt; hoặc Tạm ngưng / Danh sách đen|—",
                    "Hồ sơ pháp lý nhà cung cấp|Chờ xác minh → Đã xác minh; hoặc Không chấp nhận|—",
                    "Bảng giá tiêu chuẩn|Nháp → Chờ Giám đốc duyệt → Đang hiệu lực / đã duyệt; hoặc Trả lại|—",
                    "Khoản tiết kiệm|Ghi nhận (chưa xác nhận) → Đã xác nhận (Kế toán) → Đã thực hiện; hoặc Loại bỏ|—",
                    "Văn bản pháp lý|Còn hiệu lực / Hết hiệu lực một phần / Hết hiệu lực / Chưa có hiệu lực|—",
                },
            },
            new GuideSection("print", "In ấn, xuất file và sao chép số liệu", "Mọi người dùng nội bộ", "Đưa chứng từ ra giấy hoặc file.",
                new[] { "**In:** mở chứng từ có nút **In** (đơn mua hàng, tờ trình chỉ định, KHLCNT, hồ sơ sơ tuyển, bảng giá tiêu chuẩn, biên bản đánh giá, biên bản quyết toán…) → xem bản in → **In / lưu PDF** trên trình duyệt.", "**Đầu trang in** (tên công ty, địa chỉ, mã số thuế, điện thoại, chân trang, quốc hiệu) do Quản trị đặt ở Thiết lập → Biểu mẫu.", "**Xuất Excel:** nút trên mọi bảng danh sách; báo cáo có nút Xuất Excel riêng.", "**Xuất hồ sơ lưu trữ (ZIP):** trong chi tiết gói hoặc Sổ lưu trữ; gồm mục lục, nhật ký từng chứng từ, tệp đính kèm.", "**Sổ tay này:** nút **In / lưu PDF** ở đầu trang, mỗi chương bắt đầu một trang mới." },
                new[] { "Muốn lưu PDF: ở hộp thoại in chọn máy in “Lưu dưới dạng PDF”." },
                Array.Empty<GuideShot>()),
        });

    private static GuideSection[] AdminSections() => new[]
    {
        new GuideSection("set-alerts", "Cảnh báo và nhắc hạn tự động", "Quản trị hệ thống", "Chọn loại nhắc nào được gửi và báo trước bao nhiêu ngày.",
            new[] { "Vào **Thiết lập → Cảnh báo**.", "Mỗi dòng là một loại cảnh báo: bật / tắt và đặt **ngưỡng** (số ngày hoặc %).", "Bấm **Lưu**, hoặc **Lưu và quét ngay** để hệ thống quét ngay.", "Kênh nhận (trong hệ thống / email) chỉnh ở **Email, thông báo** và **Mẫu thông báo**." },
            new[] { "Mỗi cảnh báo chỉ gửi **một lần cho mỗi người**; nhắc duyệt chứng từ chờ lâu nhắc lại mỗi tuần." },
            Array.Empty<GuideShot>()) with
        {
            Fields = new[]
            {
                "Hạn nộp báo giá|Nhắc người mua khi RFQ sắp hết hạn|1 ngày trước hạn", "Đóng thầu|Nhắc tổ chuyên gia và bên mời thầu|2 ngày trước hạn", "Giao hàng trễ|Đơn quá hạn giao|0 ngày ân hạn",
                "Hợp đồng sắp hết hạn|Hợp đồng và bảo lãnh thực hiện|30 ngày", "Bảo lãnh tạm ứng / bảo hành|Bảo lãnh sắp hết hiệu lực|30 ngày", "Hợp đồng cần quyết định gia hạn|Báo người phụ trách và Giám đốc|Theo ngày báo trước của từng hợp đồng",
                "Nghĩa vụ hợp đồng|Nghĩa vụ sắp đến hạn / quá hạn|7 ngày", "Rủi ro nhà cung cấp tăng|NCC lên mức Cao / Nghiêm trọng|Có / không", "Hàng tồn kho cần đặt|Chạm điểm đặt lại hoặc dưới tồn an toàn|Có / không",
                "Hạn thanh toán hóa đơn|Nhắc kế toán|3 ngày", "Hồ sơ pháp lý NCC|Giấy tờ sắp hết hiệu lực|30 ngày", "Ngân sách|Phòng ban đã dùng tới ngưỡng|90%",
                "Chứng từ chờ duyệt lâu|Nhắc người duyệt|2 ngày", "Gói sắp đến hạn giai đoạn|Trước hạn của giai đoạn hiện tại|Theo cài đặt", "Gói quá hạn giai đoạn|Cảnh báo người phụ trách và Giám đốc|Nhắc lại mỗi tuần", "Đủ điều kiện mở báo giá|Báo người mua khi RFQ đủ điều kiện mở|Không cần ngưỡng",
            },
        },
        new GuideSection("set-numbering", "Mã tự sinh số chứng từ", "Quản trị hệ thống", "Đổi cách đánh số theo quy định của đơn vị.",
            new[] { "Vào **Thiết lập → Mã tự sinh**.", "Với mỗi loại chứng từ, đặt **Mã viết tắt** (1–10 chữ / số), **Mẫu số** và **Số chữ số STT** (2–8).", "Xem cột **Ví dụ số tiếp theo** để kiểm tra, rồi **Lưu**.", "Có thể bấm một **mẫu gợi ý** để áp cho mọi loại." },
            new[] { "Thay đổi chỉ áp dụng cho chứng từ tạo mới; số đã cấp giữ nguyên.", "Mẫu phải có đúng **một {STT} ở cuối**; độ dài số chứng từ tối đa 30 ký tự." },
            Array.Empty<GuideShot>()) with
        {
            Fields = new[] { "{MA}|Mã viết tắt của loại chứng từ|Ví dụ PR", "{YYYY} / {YY}|Năm 4 số / 2 số|Số thứ tự đếm lại khi năm đổi", "{MM}, {DD}|Tháng, ngày|Có tháng thì đếm lại mỗi tháng", "{STT}|Số thứ tự|Bắt buộc, đặt cuối" },
        },
        new GuideSection("set-security", "Bảo mật đăng nhập (2FA)", "Quản trị hệ thống", "Bắt buộc xác thực hai lớp cho các vai trò nhạy cảm.",
            new[] { "Vào **Thiết lập → Bảo mật đăng nhập**.", "Chọn **vai trò bắt buộc xác thực hai lớp** (khuyến nghị tối thiểu Quản trị, Giám đốc, Kế toán – người duyệt và chi tiền).", "Đặt **tên hiển thị trong ứng dụng xác thực**, bấm **Lưu**.", "Người dùng thuộc vai trò đó chưa bật 2FA sẽ bị chuyển tới trang bật 2FA và chưa dùng được chức năng khác." },
            new[] { "Cổng nhà cung cấp chưa áp dụng 2FA.", "Người dùng mất điện thoại: Phân quyền người dùng → **Đặt lại 2FA**." },
            Array.Empty<GuideShot>()),
        new GuideSection("set-legal", "Mốc thời gian theo luật", "Quản trị hệ thống", "Cập nhật số ngày tối thiểu khi quy định thay đổi.",
            new[] { "Vào **Thiết lập → Mốc thời gian theo luật**.", "Chỉnh **Căn cứ pháp lý**, các số ngày tối thiểu, ngưỡng gói quy mô nhỏ, từ khóa nhận biết lĩnh vực và thời hạn lưu trữ.", "Chọn **Chặn thao tác vi phạm** (bỏ chọn: chỉ cảnh báo), bấm **Lưu**." },
            new[] { "Ngày làm việc **không** tính thứ Bảy, Chủ nhật; ngày nghỉ lễ cần tự cân nhắc.", "Hệ thống áp dụng ngay cho các gói thầu trình duyệt, phát hành, sửa đổi HSMT và chào hàng cạnh tranh **sau đó**." },
            Array.Empty<GuideShot>()) with
        {
            Fields = new[]
            {
                "Đấu thầu rộng rãi / hạn chế – trong nước|Chuẩn bị HSDT tối thiểu|18 ngày", "Đấu thầu – quốc tế|Chuẩn bị HSDT tối thiểu|35 ngày", "Gói quy mô nhỏ – trong nước / quốc tế|Chuẩn bị HSDT tối thiểu|9 / 18 ngày",
                "Ngưỡng gói nhỏ|Xây lắp, hỗn hợp không quá / hàng hóa, phi tư vấn không quá|20 tỷ / 10 tỷ", "Sửa đổi HSMT trước đóng thầu|Số ngày; gói nhỏ: ngày làm việc|10 ngày / 3 ngày làm việc", "Chào hàng cạnh tranh|Từ phát hành đến hạn nộp|5 ngày làm việc",
                "Từ khóa Xây lắp, hỗn hợp|Nhận biết lĩnh vực của gói|xây lắp, xây dựng, thi công, hỗn hợp, EPC", "Từ khóa Tư vấn|Nhận biết lĩnh vực tư vấn|tư vấn", "Thời hạn lưu trữ|Tính từ khi đóng hồ sơ|10 năm",
            },
        },
        new GuideSection("set-tiers", "Hạn mức và thời gian thực hiện gói", "Quản trị hệ thống", "Đặt thời gian chuẩn của từng giai đoạn theo giá gói, lĩnh vực và hình thức.",
            new[] { "Vào **Thiết lập → Hạn mức & thời gian gói**.", "Chọn bộ: **Mặc định**, hoặc theo **lĩnh vực** và / hoặc **hình thức mua sắm**.", "Với mỗi hạn mức: **Tên hạn mức**, **Giá gói tối đa** (trước VAT), số ngày cho từng giai đoạn (tổng ngày tự tính).", "Hạn mức cuối cùng để trống giá trị tối đa (không giới hạn). **Lưu**." },
            new[] { "Gói dùng bộ cụ thể nhất theo thứ tự: lĩnh vực + hình thức → lĩnh vực → hình thức → Mặc định.", "Giá trị tối đa của các hạn mức phải **tăng dần**.", "Quá thời gian thì gói được cảnh báo quá hạn ở trang **Tiến độ gói**; **Khôi phục mặc định** sẽ mất cấu hình hiện tại." },
            Array.Empty<GuideShot>()),
        new GuideSection("set-access", "Quyền theo gói thầu", "Quản trị; nhân viên mua hàng", "Giới hạn ai được sửa từng gói.",
            new[] { "Vào **Thiết lập → Quyền theo gói thầu**, tìm gói ở danh sách bên trái.", "Chọn người dùng, chọn quyền **Thành viên** (sửa được) hoặc **Chỉ xem**, bấm **Thêm**.", "Gỡ thành viên bằng nút **Gỡ**." },
            new[] { "Gói **chưa phân thành viên**: mọi nhân viên mua hàng được chỉnh sửa như trước.", "Đã phân thành viên: chỉ **người lập gói, người phụ trách, thành viên** (cùng Ban Giám đốc, Quản trị) được sửa / hủy; **Chỉ xem** và các nhân viên mua hàng khác chỉ xem." },
            Array.Empty<GuideShot>()),
        new GuideSection("set-email", "Email và mẫu thông báo", "Quản trị hệ thống", "Cho phép hệ thống gửi email và chỉnh nội dung.",
            new[] { "Vào **Thiết lập → Email, thông báo**: nhập **Máy chủ SMTP**, **Cổng**, **Tài khoản đăng nhập**, **Mật khẩu**, **Email người gửi**, **Tên người gửi**, **Địa chỉ trang web** (để tạo liên kết trong email).", "Bấm **Gửi email thử** (để trống ô nhận = gửi cho bạn) trước khi bật **Gửi email thông báo**.", "Vào **Mẫu thông báo** để sửa tiêu đề và nội dung (HTML) có mã chèn, **Xem trước**; chọn **kênh nhận theo loại thông báo**; có nút khôi phục mẫu mặc định.", "Mục **Tình hình gửi** cho biết số thông báo chờ gửi, email đã xử lý 7 ngày qua, người dùng chưa có email / tắt nhận email." },
            new[] { "Mỗi chu kỳ, thông báo chưa đọc (trong 3 ngày) được gửi tới email người nhận – trừ người tắt nhận email và loại thông báo đã tắt email.", "Mật khẩu để trống khi lưu = giữ mật khẩu cũ." },
            Array.Empty<GuideShot>()),
        new GuideSection("set-print", "Biểu mẫu in", "Quản trị hệ thống", "Đặt thông tin công ty in trên đầu và chân biểu mẫu.",
            new[] { "Vào **Biểu mẫu** (Danh mục) → **Thông tin công ty in trên đầu biểu mẫu**.", "Nhập **Tên công ty**, **Địa chỉ**, **Mã số thuế**, **Điện thoại**, **Chân trang** (ví dụ mã biểu mẫu ISO, lần ban hành), chọn có **In quốc hiệu** hay không.", "Xem **Xem trước đầu trang in**, bấm **Lưu**." },
            new[] { "Áp dụng cho: đơn đặt hàng, tờ trình chỉ định, KHLCNT, hồ sơ sơ tuyển, bảng giá tiêu chuẩn." },
            Array.Empty<GuideShot>()),
        new GuideSection("set-supplier", "Tiêu chí đánh giá nhà cung cấp", "Quản trị; mua hàng", "Đặt tiêu chí và trọng số đánh giá định kỳ nhà cung cấp.",
            new[] { "Vào **Thiết lập → Tiêu chí đánh giá NCC**.", "Mỗi tiêu chí có **Tên**, **Trọng số**, **Hướng dẫn chấm điểm** (thang 1–5).", "Trọng số được quy về tỷ lệ – tổng **không bắt buộc 100**. Bấm **Lưu**." },
            new[] { "Điểm tổng hợp = trung bình có trọng số các tiêu chí trên phiếu đánh giá; nhà cung cấp chưa có phiếu dùng tỷ lệ giao đúng hạn và hàng đạt.", "Ngưỡng xếp loại A / B / C chỉnh ở Danh mục → Xếp loại NCC." },
            Array.Empty<GuideShot>()),
        new GuideSection("set-backup", "Sao lưu và phục hồi", "Quản trị hệ thống", "Bảo đảm dữ liệu không mất và kiểm tra khả năng phục hồi.",
            new[] { "Vào **Thiết lập → Sao lưu & phục hồi**.", "Bấm **Sao lưu ngay** để tạo bản sao lưu thủ công; xem danh sách bản sao lưu (thời điểm, loại: Thủ công / Định kỳ / Trước nâng cấp, tệp, dung lượng, kết quả).", "Bật **Sao lưu tự động** (hằng ngày, giữ 7 bản cuốn chiếu).", "Bấm **Diễn tập phục hồi** để kiểm chứng bản sao lưu: hệ thống phục hồi vào CSDL tạm, đối chiếu số dòng các bảng chính rồi xóa CSDL tạm, **không ảnh hưởng dữ liệu đang chạy**.", "Xem **Phiên bản lược đồ** (migration đã áp / còn chưa áp)." },
            new[] { "Tệp sao lưu nằm trên máy chủ SQL Server (Docker: volume eproc-backup). **Sao chép ra ngoài máy chủ** bằng scripts/backup.ps1 – bản sao cùng máy không phải sao lưu thật sự.", "Hệ thống tự sao lưu trước khi nâng cấp CSDL." },
            Array.Empty<GuideShot>()),
    };
}
