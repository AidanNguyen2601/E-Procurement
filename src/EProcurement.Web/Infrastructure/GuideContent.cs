namespace EProcurement.Web.Infrastructure;

/// <summary>Ảnh minh họa trong sổ tay: tên tệp trong wwwroot/guide (không phần mở rộng) và chú thích</summary>
public record GuideShot(string File, string Caption, string[]? Legend = null);

/// <summary>Một nghiệp vụ trong sổ tay: ai làm, để làm gì, các bước, lưu ý, ảnh minh họa và liên kết mở thẳng chức năng</summary>
public record GuideSection(string Key, string Title, string Who, string Purpose, string[] Steps, string[] Notes, GuideShot[] Shots, string? Url = null, string? UrlLabel = null)
{
    /// <summary>Bảng trường nhập: "Tên|Ý nghĩa|Quy tắc"</summary>
    public string[] Fields { get; init; } = Array.Empty<string>();
    /// <summary>Bảng trạng thái: "Trạng thái|Ý nghĩa|Bước tiếp theo"</summary>
    public string[] Statuses { get; init; } = Array.Empty<string>();
    /// <summary>Quy tắc hệ thống tự kiểm tra</summary>
    public string[] Rules { get; init; } = Array.Empty<string>();
    /// <summary>Ví dụ làm từng bước với dữ liệu mẫu</summary>
    public string[] Example { get; init; } = Array.Empty<string>();
    /// <summary>Sự cố thường gặp: "Triệu chứng|Cách xử lý"</summary>
    public string[] Trouble { get; init; } = Array.Empty<string>();
}

public record GuideChapter(string Key, string Title, string Icon, string Intro, GuideSection[] Sections);

/// <summary>
/// Nội dung sổ tay hướng dẫn sử dụng. Chữ **đậm** trong bước / lưu ý được hiển thị đậm. Ảnh chụp từ dữ liệu mẫu (MAU-…).
/// Khi đổi giao diện hoặc nghiệp vụ, sửa ở đây và chụp lại ảnh (docs/VAN-HANH.md, mục 16).
/// </summary>
public static partial class GuideContent
{
    private static GuideShot P(string file, string caption) => new(file, caption);
    private static GuideSection S(string key, string title, string who, string purpose, string[] steps, string[] notes, GuideShot[] shots, string? url = null, string? urlLabel = null)
        => new(key, title, who, purpose, steps, notes, shots, url, urlLabel);
    private static readonly string[] None = Array.Empty<string>();

    private static readonly List<GuideChapter> Base = new List<GuideChapter>
    {
        new("start", "Bắt đầu sử dụng", "layout", "Đăng nhập, làm quen giao diện, vai trò và các tiện ích dùng chung. Đọc chương này trước khi vào các nghiệp vụ.", new[]
        {
            S("login", "Đăng nhập, đổi mật khẩu và bảo mật", "Mọi người dùng nội bộ", "Vào hệ thống bằng tài khoản do Quản trị cấp.",
                new[] { "Mở địa chỉ hệ thống, nhập **Tên đăng nhập** và **Mật khẩu**, bấm **Đăng nhập**.", "Lần đầu nên đổi mật khẩu: bấm tên của bạn ở góc phải trên → **Đổi mật khẩu**.", "Muốn bảo mật hơn: tên của bạn → **Bảo mật tài khoản** để bật **xác thực hai lớp (2FA)** bằng ứng dụng trên điện thoại và lưu mã khôi phục.", "Thoát: tên của bạn → **Đăng xuất**." },
                new[] { "Nhà cung cấp **không** đăng nhập ở đây mà dùng **Cổng nhà cung cấp** (xem chương 10).", "Nhập sai mật khẩu nhiều lần liên tiếp, tài khoản bị khóa tạm thời; liên hệ Quản trị nếu cần mở sớm.", "Một số vai trò bắt buộc bật 2FA và không thể tắt." },
                new[] { P("login", "Màn hình đăng nhập") }),
            S("layout", "Làm quen giao diện", "Mọi người dùng nội bộ", "Biết từng khu vực trên màn hình và tìm chức năng nhanh.",
                new[] { "**Menu bên trái** chia theo nhóm nghiệp vụ: Kế hoạch & yêu cầu → Lựa chọn nhà cung cấp → Hợp đồng & thanh toán → Nguồn cung → Báo cáo → Danh mục → Thiết lập. Nhóm nào bạn không có quyền sẽ không hiện.", "Ô **Tìm chức năng, chứng từ…** ở đầu menu: gõ vài chữ để lọc chức năng; từ 2 ký tự, hệ thống còn gợi ý **chứng từ, nhà cung cấp, hàng hóa** (theo số, tên, mã số thuế, mã vạch) trong phạm vi bạn được xem. Gõ đúng một số chứng từ rồi nhấn Enter để mở thẳng.", "Nút **Đề nghị mua hàng** trên thanh trên cùng: tạo nhanh đề nghị từ bất kỳ màn hình nào.", "**Chuông** là thông báo: số đỏ là việc cần xử lý; bấm để xem và mở thẳng chứng từ.", "**VI / EN** chuyển ngôn ngữ giao diện.", "**Thu gọn / Ẩn** ở chân menu để mở rộng vùng làm việc." },
                new[] { "Có thể đổi vị trí menu (trái, phải, trên, dưới), màu chủ đạo và cỡ chữ ở **Giao diện** (tên của bạn → Giao diện)." },
                new[] { P("dashboard", "Dashboard: tổng quan công việc và số liệu chính"), P("appearance", "Trang Giao diện: chọn vị trí menu, màu chủ đạo, phông chữ") }, "/Home", "Mở Dashboard"),
            S("dashboard-widgets", "Tùy chỉnh Dashboard theo widget", "Mọi người dùng nội bộ; Quản trị đặt mặc định theo vai trò", "Chọn số liệu bạn cần thấy ở trang chủ, theo thứ tự và kích thước bạn muốn.",
                new[] { "Ở Dashboard bấm **Tùy chỉnh Dashboard**.", "**Đổi chỗ**: giữ tiêu đề widget rồi kéo tới vị trí mới (chuột hoặc ngón tay; kéo tới mép màn hình thì trang tự cuộn), hoặc dùng nút ◀ ▶. **Đổi độ rộng**: chọn ở ô **Rộng** (3/12 đến 12/12). **Xóa**: nút ✕.", "**Thêm**: bấm **+ Thêm widget** rồi chọn: việc cần làm, ô số liệu, biểu đồ chi tiêu theo tháng / nhóm hàng, top nhà cung cấp, đề nghị của tôi, đơn hàng chờ giao.", "Chỉnh tham số ngay trên widget: số tháng của biểu đồ, số dòng của danh sách.", "**Báo cáo đã lưu**: thêm widget này, chọn một báo cáo ở **Báo cáo động**, chọn dạng bảng / thanh ngang / cột và đặt tiêu đề riêng. Thêm được nhiều lần.", "Số liệu hiện ngay khi thêm hoặc đổi tham số, nhưng chỉ được giữ khi bấm **Lưu bố cục**. Tập đoàn nhiều pháp nhân: tick **Chỉ áp dụng cho pháp nhân** để lưu riêng cho pháp nhân đang chọn. **Về mặc định** bỏ bố cục đang áp dụng (bản riêng của pháp nhân trước, rồi tới bản dùng chung).", "**Quản trị**: ở chế độ tùy chỉnh bấm tên một vai trò để đặt bố cục mặc định cho cả vai trò đó; tick **Áp dụng cả cho người đã tự tùy chỉnh** nếu muốn thay luôn bố cục riêng của họ (hệ thống hỏi lại trước khi ghi)." },
                new[] { "Bố cục lưu theo tài khoản nên giữ nguyên khi đổi máy. Thứ tự ưu tiên: bố cục riêng tại pháp nhân → bố cục riêng dùng chung → mặc định vai trò tại pháp nhân → mặc định vai trò dùng chung → mặc định hệ thống. Xem hợp nhất tập đoàn thì chỉ dùng các bản dùng chung.", "Chỉ thêm được widget mà vai trò của bạn được xem; widget số liệu chi tiêu và báo cáo không hiện cho người đề nghị.", "Widget báo cáo chỉ dùng báo cáo của bạn hoặc báo cáo đã chia sẻ (mặc định theo vai trò chỉ dùng báo cáo chia sẻ) và chỉ lấy dữ liệu của pháp nhân đang làm việc.", "Tối đa 30 widget. Mặc định vai trò chỉ đổi cho người chưa tự tùy chỉnh, trừ khi quản trị chọn áp dụng cho tất cả." },
                new[] { P("dashboard-edit", "Chế độ tùy chỉnh: kéo thả, đổi độ rộng, tham số, thêm / xóa widget"), P("dashboard-report", "Widget báo cáo đã lưu hiển thị dạng biểu đồ trên Dashboard") }, "/?edit=true", "Mở chế độ tùy chỉnh"),
            S("mobile-app", "Dùng ứng dụng điện thoại", "Người đề nghị, người duyệt", "Xem việc đang chờ và duyệt đề nghị, đơn hàng khi không ngồi ở máy.",
                new[] { "Mở ứng dụng, nhập **địa chỉ máy chủ** (Quản trị cung cấp), tên đăng nhập và mật khẩu như trên web; tài khoản bật xác thực hai lớp thì nhập thêm mã 6 số.", "**Trang chủ**: việc cần làm theo vai trò và các số liệu chính.", "**Chờ duyệt**: bấm một hồ sơ để xem dòng hàng, lịch sử, cảnh báo; bấm **Duyệt** hoặc **Từ chối / Trả lại** rồi nhập mật khẩu để ký. Duyệt được đề nghị, đơn hàng, kết quả chào hàng, tờ trình chỉ định thầu, kế hoạch & kết quả đấu thầu, kế hoạch lựa chọn nhà thầu, danh sách ngắn, bảng giá tiêu chuẩn.", "**Đề nghị**: bấm **Tạo đề nghị**, thêm hàng từ danh mục hoặc tự nhập, **Lưu nháp** hoặc **Gửi duyệt**; mở bản nháp / bị từ chối rồi bấm biểu tượng bút để sửa.", "**Thông báo**: điện thoại hiện thông báo mới (cho phép khi được hỏi); đang mở thì sau khoảng 1 phút, đã đóng thì từ 15 phút trở lên.", "**Đổi mật khẩu**: biểu tượng tài khoản ở góc trên; bị buộc đổi thì ứng dụng tự mở màn hình đổi khi đăng nhập.", "**Duyệt thêm** (Giám đốc, Quản trị): thanh toán, hóa đơn ngoại lệ, đổi tài khoản NCC, kế hoạch năm, chuyển ngân sách, phụ lục / quyết toán / điều chỉnh giá hợp đồng. Trên danh sách chờ duyệt có ô tìm, bộ lọc nhóm, sắp xếp, **Tải thêm**; bấm **Chọn** để duyệt nhiều hồ sơ cùng lúc bằng một lần ký.", "**Cài đặt** (menu ba chấm): bật **ký bằng vân tay / khuôn mặt**, **khóa ứng dụng**, đổi **ngôn ngữ Việt / Anh**, giao diện **sáng / tối**, chọn loại thông báo và giờ im lặng. **Ủy quyền duyệt** cũng ở menu này. Bấm biểu tượng chia sẻ ở hồ sơ để gửi văn bản và liên kết web.", "**Nhận hàng bằng quét mã** (Nhân viên mua hàng, Quản trị): ở Trang chủ bấm **Nhận hàng**, chọn đơn hoặc bấm **Quét mã** để quét **mã QR trên bản in PO**. Trong đơn bấm biểu tượng quét (**Quét hàng**) rồi quét mã vạch từng mặt hàng (mỗi lần quét cộng 1, không vượt số còn lại), chỉnh số lượng nếu cần, bấm **Lập phiếu nhận** rồi **Xác nhận nhận hàng** để tạo phiếu nhập kho. Không quét được thì bấm **Nhập mã**. Mã vạch mặt hàng khai ở Danh mục → Mặt hàng.", "Nhiều pháp nhân: bấm biểu tượng tòa nhà ở góc trên để chuyển." },
                new[] { "Hồ sơ đấu thầu trên điện thoại là **bản tóm tắt**; tệp đính kèm và biên bản xem trên web trước khi quyết định. Báo cáo thẩm định và giải quyết kiến nghị vẫn làm trên web.", "Không dùng dịch vụ đẩy: Android có thể hoãn thông báo khi tiết kiệm pin. Điện thoại chỉ tải lên được **ảnh hàng nhận** (khi lập phiếu nhận); tệp khác đính kèm trên web, và web chỉ cho đính kèm khi hồ sơ còn đang soạn.", "**Mất mạng:** ứng dụng vẫn hiện dữ liệu đã xem gần nhất kèm dải cam ghi giờ; chỉ xem được, duyệt và lập đề nghị cần mạng.", "**Thiết bị đăng nhập** và **Xác thực hai lớp** nằm ở menu tài khoản (dấu ba chấm): thu hồi máy cũ / bị mất, bật hai lớp bằng khóa nhập vào ứng dụng xác thực và lưu mã khôi phục. Tệp đính kèm hiện ở màn chi tiết hồ sơ (Giám đốc, Mua hàng, Quản trị). Bấm thông báo mở thẳng hồ sơ.", "Ký bằng sinh trắc dùng khóa riêng của máy; đổi mật khẩu hoặc đăng xuất thì khóa mất hiệu lực và phải bật lại. Tiếng Anh dịch giao diện và phần lớn nhãn, thông báo của máy chủ; tên hồ sơ, tiêu đề và dữ liệu nhập giữ nguyên. Chia sẻ chỉ gửi văn bản và liên kết, không gửi PDF.", "Mất điện thoại: đổi mật khẩu trên web, mọi phiên trên điện thoại mất hiệu lực ngay.", "**Nhận hàng**: có thể **chụp hoặc chọn tối đa 6 ảnh** hàng nhận (tự thu nhỏ); ảnh gửi lên sau khi lập phiếu, xem ở phiếu nhận hàng trên web và ở tệp đính kèm của đơn hàng. Người lập phiếu thêm được ảnh trong 48 giờ. Công ty có nhiều kho thì chọn **Kho nhập**." },
                new[] { P("mobile-app", "Ứng dụng điện thoại: trang chủ, danh sách chờ duyệt, chi tiết hồ sơ và ký xác nhận") }),
            S("notify", "Thông báo và việc cần xử lý", "Mọi người dùng nội bộ", "Không bỏ sót chứng từ chờ bạn duyệt hoặc xử lý.",
                new[] { "Bấm **chuông** trên thanh trên cùng để xem thông báo mới nhất.", "Bấm vào một thông báo để mở đúng chứng từ; thông báo được đánh dấu đã đọc.", "Vào **Thông báo** để xem toàn bộ, lọc theo thời gian, chọn số dòng mỗi trang.", "Quản trị có thể nối thông báo sang email, Microsoft Teams và Zalo (xem chương 12)." },
                new[] { "Thông báo loại **Cần xử lý** (việc đang chờ bạn) khác loại **Cảnh báo** (hết hạn, vượt ngưỡng, rủi ro)." },
                new[] { P("notifications", "Danh sách thông báo") }, "/Notifications", "Mở Thông báo"),
            S("roles", "Vai trò và quyền hạn", "Mọi người dùng nội bộ", "Biết vai trò của mình được làm gì ở từng bước.",
                new[] { "**Người đề nghị**: lập đề nghị mua hàng của phòng mình, theo dõi tiến độ.", "**Trưởng bộ phận**: duyệt đề nghị và kế hoạch của phòng.", "**Ban Giám đốc**: duyệt đề nghị vượt ngưỡng, KHLCNT, kết quả lựa chọn nhà cung cấp, đơn hàng vượt ngưỡng, thanh toán, quyết toán; ký xác nhận bằng mật khẩu.", "**Nhân viên mua hàng**: gom gói, tổ chức lựa chọn nhà cung cấp, lập hợp đồng và đơn hàng, nhận hàng.", "**Kế toán**: hóa đơn, đối chiếu ba bên, đề nghị thanh toán, chi, xác nhận tiết kiệm.", "**Quản trị hệ thống**: người dùng, phân quyền, ma trận phê duyệt, danh mục, tích hợp, dữ liệu mẫu." },
                new[] { "Tài khoản dùng thử và mật khẩu mẫu có ở trang **Kịch bản nghiệp vụ** (Thiết lập → Kịch bản nghiệp vụ).", "Quản trị có thể thu hẹp quyền từng vai trò ở **Thiết lập phân quyền**; chức năng bị tắt sẽ báo không có quyền." },
                new[] { P("users", "Quản trị: danh sách người dùng và vai trò") }),
        }),

        new("common", "Thao tác chung trên danh sách và biểu mẫu", "sliders", "Các thao tác giống nhau ở hầu hết màn hình: lọc, phân trang, chọn cột, xuất Excel, ký duyệt, đính kèm.", new[]
        {
            S("list", "Lọc, phân trang, chọn cột, xuất Excel", "Mọi người dùng nội bộ", "Tìm đúng chứng từ trong danh sách dài và đưa dữ liệu ra Excel.",
                new[] { "**Bộ lọc thời gian**: chọn **Năm**, hoặc **Từ ngày – Đến ngày**, hoặc **Chọn nhanh** (hôm nay, 7 / 30 / 90 ngày qua, tháng này, tháng trước, quý này, từ đầu năm). Nhập khoảng ngày thì bỏ qua năm. Bấm **Lọc** để áp dụng.", "Kết hợp thêm lọc theo trạng thái, nhà cung cấp, phòng ban, từ khóa… rồi bấm **Lọc**.", "**Phân trang**: chọn 10 / 25 / 50 / 100 / Tất cả ở chân bảng; lựa chọn được nhớ cho lần sau.", "Nút **Cột** (trên bảng): ẩn / hiện cột, đổi thứ tự (kéo tiêu đề hoặc bấm ▲ ▼), kéo mép tiêu đề để đổi độ rộng. Thiết lập lưu theo tài khoản nên đổi máy vẫn giữ, và áp dụng chung cho mọi trang chi tiết cùng loại. Cột có ô nhập hoặc ô tích thì không ẩn được.", "Nút **Xuất Excel**: tải file .xlsx đúng như đang thấy (các cột đang hiện, mọi dòng kể cả các trang khác)." },
                new[] { "File Excel nhận kiểu: ngày, số, phần trăm ghi đúng kiểu để tính toán; mã có số 0 đứng đầu (mã số thuế, số điện thoại) giữ nguyên là chữ.", "Danh sách **Yêu cầu mua sắm** phân trang phía máy chủ nên có nút **Xuất Excel** riêng xuất toàn bộ kết quả lọc (tối đa 20.000 dòng).", "Một lần xuất tối đa 50.000 dòng; nếu quá, lọc bớt trước." },
                new[] { P("purchase-orders", "Danh sách đơn hàng: bộ lọc thời gian ở trên, nút Xuất Excel và Cột ở góc bảng, chọn số dòng ở chân bảng"), P("pr-list", "Danh sách đề nghị mua hàng với bộ lọc, trạng thái và phân trang") }, "/PurchaseOrders", "Thử trên danh sách đơn hàng"),
            S("sign", "Phê duyệt và ký xác nhận", "Người có thẩm quyền duyệt", "Duyệt hoặc trả lại chứng từ có ghi nhận người, giờ và ý kiến.",
                new[] { "Vào **Chờ tôi duyệt** (menu trái) hoặc bấm chuông để thấy các chứng từ đến lượt bạn.", "Mở chứng từ để xem chi tiết (hoặc duyệt ngay trên dòng nếu có ô **Ý kiến** và **Mật khẩu ký**).", "Nhập **Ý kiến** (bắt buộc khi từ chối / trả lại), nhập **Mật khẩu ký** của bạn, bấm **Duyệt** hoặc **Từ chối / Trả lại**.", "Người lập nhận thông báo kết quả; mọi quyết định được ghi vào **Nhật ký** của chứng từ." },
                new[] { "Mật khẩu ký chính là mật khẩu đăng nhập; không nhập đúng thì không duyệt được.", "Trưởng bộ phận và Ban Giám đốc có thể **ủy quyền duyệt** cho người khác trong một khoảng thời gian: tên của bạn → **Ủy quyền duyệt**." },
                new[] { P("approvals", "Chứng từ chờ tôi duyệt: đề nghị mua hàng, nguồn cung, đấu thầu, tờ trình chỉ định") }, "/Approvals", "Mở Chờ tôi duyệt"),
            S("attach", "Đính kèm tệp, nhật ký và truy vết", "Mọi người dùng nội bộ", "Lưu tài liệu liên quan vào chứng từ và biết ai đã làm gì.",
                new[] { "Trong chi tiết chứng từ, tìm khung **Tệp đính kèm** → chọn tệp → tải lên.", "Khung **Nhật ký** liệt kê từng bước: ai, lúc nào, làm gì, ý kiến.", "Quản trị và Ban Giám đốc xem được **Nhật ký thay đổi dữ liệu** (Báo cáo → Nhật ký thay đổi dữ liệu) để truy vết mọi thay đổi." },
                new[] { "Tệp đính kèm có giới hạn dung lượng và loại tệp; tệp không hợp lệ bị từ chối kèm lý do.", "Chứng từ đã duyệt hoặc đã đóng thường **không sửa được**; muốn thay đổi phải tạo phụ lục / điều chỉnh theo quy trình." },
                new[] { P("pr-details", "Chi tiết một đề nghị: thông tin, hàng hóa, tệp đính kèm và nhật ký duyệt") }),
        }),

        new("pr", "Đề nghị mua hàng và phê duyệt", "file-text", "Điểm khởi đầu của mọi nhu cầu mua sắm: phòng ban lập đề nghị, cấp có thẩm quyền duyệt, rồi chuyển cho bộ phận mua hàng.", new[]
        {
            S("pr-create", "Lập đề nghị mua hàng", "Người đề nghị", "Đưa nhu cầu mua hàng hóa / dịch vụ lên để được duyệt.",
                new[] { "Bấm nút **Đề nghị mua hàng** trên thanh trên cùng (hoặc Yêu cầu mua sắm → tạo mới).", "Nhập **Nội dung đề nghị**, chọn **Ngày cần hàng** và **Mức độ**, ghi **Mục đích sử dụng**.", "Ở **Chi tiết hàng hóa / dịch vụ** chọn hàng trong danh mục để tự điền đơn vị và giá tham khảo; hàng không có trong danh mục thì giữ “Hàng ngoài danh mục” và nhập tay. Nhập **Số lượng** và **Đơn giá dự toán**; bấm **+ Thêm dòng** cho hàng tiếp theo.", "Chọn **Tài liệu đính kèm** (báo giá tham khảo, ảnh, bản vẽ) nếu có; người duyệt và bộ phận mua hàng xem được.", "Bấm **Lưu nháp** để lưu chưa gửi, hoặc **Lưu & gửi duyệt** để chuyển cho cấp duyệt.", "Mua lại hàng cũ: mở đề nghị trước đó, bấm **Sao chép** rồi sửa số lượng, ngày cần hàng.", "Mua đều đặn: bấm **Lặp định kỳ**, chọn chu kỳ và ngày bắt đầu. Đến ngày hệ thống tạo **đề nghị nháp** và báo cho bạn; xem, tạm dừng hoặc xóa lịch ở **Yêu cầu mua sắm → Đề nghị định kỳ**." },
                new[] { "Tệp chỉ thêm / xóa được khi đề nghị còn **Nháp** hoặc **Từ chối**. Sao chép không chép tệp và lấy giá tham khảo hiện tại.", "Đề nghị định kỳ chỉ tạo nháp, bạn phải tự gửi duyệt.", "Số PR tự sinh khi lưu.", "Hệ thống đối chiếu **ngân sách còn lại** của phòng; nếu vượt sẽ gắn cảnh báo “Vượt ngân sách” cho người duyệt.", "Đề nghị đã gửi duyệt thì không sửa được; nếu bị **trả lại** thì sửa và gửi lại." },
                new[] { P("pr-create", "Biểu mẫu tạo đề nghị mua hàng") }, "/PurchaseRequests/Create", "Mở form tạo đề nghị"),
            S("pr-approve", "Duyệt đề nghị (Trưởng bộ phận, Ban Giám đốc)", "Trưởng bộ phận; Ban Giám đốc", "Cho phép hoặc trả lại đề nghị theo ma trận phê duyệt.",
                new[] { "Vào **Chờ tôi duyệt**, mục **Đề nghị mua hàng**.", "Xem **Dự toán**, nhãn **Vượt ngân sách** (nếu có) và **Cấp duyệt** hiện tại; bấm số PR để xem chi tiết.", "Nhập ý kiến, mật khẩu ký rồi **Duyệt** hoặc **Từ chối**.", "Đề nghị vượt ngưỡng (mặc định 50 triệu, Quản trị cấu hình ở Ma trận phê duyệt) tiếp tục lên **Ban Giám đốc**; đủ cấp thì chuyển bộ phận mua hàng." },
                new[] { "Từ chối / trả lại **phải có lý do**.", "Khi vắng mặt, dùng ủy quyền để người khác duyệt thay." },
                new[] { P("approvals", "Hàng đợi duyệt của Giám đốc"), P("pr-details", "Chi tiết đề nghị và nhật ký duyệt") }, "/Approvals", "Mở Chờ tôi duyệt"),
            S("pr-track", "Theo dõi đề nghị và nhận kết quả", "Người đề nghị; Mua hàng", "Biết đề nghị đang ở đâu và đã sinh ra đơn hàng nào.",
                new[] { "Vào **Yêu cầu mua sắm**: danh sách mặc định là đề nghị của bạn; bộ phận mua hàng chọn phạm vi **Tất cả**.", "Lọc theo **trạng thái** (Nháp, Chờ duyệt, Đã duyệt, Đang mua, Hoàn tất, Từ chối), năm hoặc khoảng ngày, phòng ban, từ khóa.", "Bấm số PR để xem tiến độ, nhật ký duyệt và các đơn hàng phát sinh.", "Bộ phận mua hàng nhận các đề nghị **Đã duyệt** để chọn hình thức lựa chọn nhà cung cấp hoặc gom vào gói." },
                new[] { "Bấm **Xuất Excel** (nút xanh) trên danh sách để tải toàn bộ kết quả lọc." },
                new[] { P("pr-list", "Danh sách đề nghị mua hàng") }, "/PurchaseRequests", "Mở danh sách đề nghị"),
        }),

        new("plan", "Kế hoạch năm, ngân sách và gói mua sắm", "clipboard", "Lập kế hoạch mua sắm theo năm, theo dõi ngân sách, gom nhu cầu thành gói và trình kế hoạch lựa chọn nhà cung cấp (KHLCNT).", new[]
        {
            S("plan-year", "Kế hoạch mua sắm năm", "Trưởng phòng; Ban Giám đốc", "Mỗi phòng dự kiến nhu cầu cả năm theo quý.",
                new[] { "Vào **Kế hoạch mua sắm năm** → tạo kế hoạch cho phòng và năm; nhập các dòng nhu cầu theo quý.", "Gửi duyệt; **Ban Giám đốc** duyệt hoặc trả lại kèm ý kiến.", "Đến kỳ, từ kế hoạch đã duyệt tạo **đề nghị mua hàng** mà không phải nhập lại." },
                new[] { "Kế hoạch bị trả lại thì sửa theo ý kiến rồi gửi lại." },
                new[] { P("plans", "Danh sách kế hoạch năm"), P("plan-details", "Chi tiết một kế hoạch năm") }, "/Plans", "Mở kế hoạch năm"),
            S("budget", "Ngân sách và dự toán – thực tế", "Mua hàng; Kế toán; Giám đốc", "Kiểm soát chi theo ngân sách từng phòng.",
                new[] { "**Ngân sách**: xem hạn mức, đã dùng, còn lại theo phòng ban và năm.", "**Dự toán – thực tế**: so sánh theo từng dòng BOQ và theo gói, cho mọi hình thức lựa chọn." },
                new[] { "Quản trị / Kế toán cập nhật hạn mức; đề nghị vượt ngân sách vẫn gửi được nhưng bị gắn cờ cho người duyệt." },
                new[] { P("budgets", "Ngân sách theo phòng ban") }, "/Budgets", "Mở Ngân sách"),
            S("package", "Gom gói mua sắm", "Nhân viên mua hàng", "Gom các đề nghị đã duyệt thành một gói để tổ chức lựa chọn nhà cung cấp.",
                new[] { "Vào **Gói mua sắm** → tạo gói; chọn các **đề nghị đã duyệt** muốn gom.", "Hệ thống tính **giá gói** và **gợi ý hình thức lựa chọn** theo giá trị (chào hàng cạnh tranh, chỉ định, đấu thầu…).", "Chọn **Lĩnh vực mua sắm** chính theo loại hình của luật (Hàng hóa, Xây lắp, Dịch vụ tư vấn, Dịch vụ phi tư vấn, Hỗn hợp); gói hỗn hợp tích thêm các lĩnh vực khác. Lĩnh vực chính quyết định hạn mức thời gian.", "Chọn **Nguồn vốn**, **Loại hợp đồng**, **Tổ triển khai** từ danh mục; ghi thời gian bắt đầu tổ chức và thời gian thực hiện hợp đồng.", "Theo dõi **thanh tiến độ gói** (Gom đề nghị → Đưa vào KHLCNT → Giám đốc duyệt → Lựa chọn NCC → Hoàn tất)." },
                new[] { "Gói đã có hồ sơ lựa chọn hoặc đơn hàng đang xử lý thì không hủy được.", "Giới hạn người sửa gói ở Thiết lập → Quyền theo gói thầu." },
                new[] { P("packages", "Danh sách gói mua sắm"), P("package-details", "Chi tiết gói: thông tin, tiến độ, rủi ro, quyền, nhật ký") }, "/Packages", "Mở Gói mua sắm"),
            S("boq", "BOQ và phân tích đơn giá (gói xây lắp)", "Nhân viên mua hàng", "Lập bảng khối lượng và dự toán chi tiết cho gói xây lắp.",
                new[] { "Trong chi tiết gói, mở **BOQ** để lập bảng khối lượng phân cấp (hạng mục, đơn vị, khối lượng, đơn giá).", "Hệ thống tách **cơ cấu giá** vật liệu / nhân công / máy và lưu **phiên bản BOQ** mỗi lần thay đổi.", "Biểu tượng **ⓓ** trên dòng BOQ mở **phân tích đơn giá theo định mức**: lấy giá từ ngân hàng giá và áp dụng vào đơn giá." },
                new[] { "BOQ là căn cứ so sánh giá dự thầu, nghiệm thu khối lượng và thanh toán theo khối lượng sau này." },
                new[] { P("boq", "Bảng BOQ của gói") }, "/Packages", "Chọn một gói xây lắp"),
            S("risk", "Đánh giá rủi ro gói", "Nhân viên mua hàng", "Phát hiện sớm gói có dấu hiệu bất thường trước khi lựa chọn nhà cung cấp.",
                new[] { "Trong chi tiết gói, khung **Rủi ro gói** có điểm tự chấm: giá sát ngưỡng hình thức, chia nhỏ gói, dự toán thiếu căn cứ hoặc lệch ngân hàng giá, hình thức không cạnh tranh, ít nhà cung cấp.", "Bấm **Đánh giá rủi ro** để tích thêm các yếu tố thủ công.", "Gói từ **40 điểm** là rủi ro cao: bắt buộc nêu **biện pháp kiểm soát** trước khi trình KHLCNT." },
                new[] { "Có thể **xuất hồ sơ lưu trữ (ZIP)** của gói ngay trong khung này." },
                new[] { P("package-risk", "Chi tiết điểm rủi ro của một gói") }),
            S("khlcnt", "Kế hoạch lựa chọn nhà cung cấp (KHLCNT)", "Nhân viên mua hàng → Giám đốc", "Trình duyệt danh sách gói sẽ tổ chức lựa chọn.",
                new[] { "Từ chi tiết gói bấm **Lập KHLCNT với gói này** (hoặc **Thêm vào** một KHLCNT đang lập).", "Rà soát các gói trong kế hoạch, bấm **Trình duyệt**.", "**Giám đốc** duyệt; chỉ gói thuộc KHLCNT đã duyệt mới được tổ chức lựa chọn nhà cung cấp.", "Theo dõi **Tiến độ gói** để biết gói nào sắp hoặc đã quá hạn so với hạn mức." },
                new[] { "Trình KHLCNT có gói rủi ro cao chưa nêu biện pháp kiểm soát sẽ bị hệ thống **chặn**." },
                new[] { P("selection-plans", "Danh sách KHLCNT"), P("package-progress", "Tiến độ các gói: 6 giai đoạn và cảnh báo quá hạn") }, "/SelectionPlans", "Mở KHLCNT"),
        }),

        new("source", "Lựa chọn nhà cung cấp", "trophy", "Chọn hình thức theo giá trị và tính chất gói: chào hàng cạnh tranh, chỉ định / mua trực tiếp, đấu thầu, và các công cụ nâng cao (RFI/RFP, đấu giá ngược, sơ tuyển).", new[]
        {
            S("choose", "Chọn hình thức phù hợp", "Nhân viên mua hàng", "Biết khi nào dùng hình thức nào.",
                new[] { "**Chào hàng cạnh tranh**: gói giá trị vừa; mời từ 3 nhà cung cấp trở lên báo giá qua cổng.", "**Chỉ định / mua sắm trực tiếp**: gói nhỏ hoặc trường hợp đặc biệt (khẩn cấp, độc quyền, tương thích); thương thảo một nhà cung cấp rồi lập tờ trình.", "**Đấu thầu**: gói lớn; hồ sơ mời thầu, mở thầu, đánh giá nhiều bước, thẩm định, kết quả và kiến nghị.", "**RFI / RFP**: khảo sát thị trường hoặc mời đề xuất giải pháp trước khi lập gói.", "**Đấu giá ngược**: hàng hóa chuẩn hóa, nhà cung cấp cạnh tranh giá trực tuyến." },
                new[] { "Hệ thống gợi ý hình thức theo giá gói và lĩnh vực, người mua hàng quyết định; chọn hình thức không cạnh tranh sẽ làm tăng điểm rủi ro của gói." },
                new[] { P("packages", "Hình thức lựa chọn hiển thị trong danh sách gói") }),
            S("rfq", "Chào hàng cạnh tranh", "Mua hàng; tổ đánh giá; Giám đốc", "Mời nhiều nhà cung cấp báo giá và chọn người tốt nhất.",
                new[] { "Vào **Hồ sơ chào giá cạnh tranh** → tạo từ gói; chọn nhà cung cấp được mời (từ 3 trở lên), ngày phát hành và hạn nộp.", "**Phát hành**: hệ thống kiểm tra thời gian chuẩn bị báo giá tối thiểu (mặc định 5 ngày làm việc, cấu hình ở Thiết lập → Mốc thời gian theo luật).", "Nhà cung cấp nộp báo giá qua cổng trước hạn; báo giá được **niêm phong** đến giờ mở. Khi phát hành, gia hạn, thu hồi, hủy hoặc có kết quả, hệ thống **gửi email** cho nhà cung cấp; sắp hết hạn thì tự nhắc nhà cung cấp chưa nộp (ngày nhắc đặt ở Thiết lập → Cảnh báo). Thư đã gửi xem ở khung **Email gửi NCC**; thư lỗi bấm **Gửi lại**.", "Khi đến hạn: **mở báo giá**, so sánh giá, đánh giá kỹ thuật và chấm điểm; báo giá không đạt bị loại.", "Trình **Giám đốc** duyệt nhà cung cấp và giá, sau đó **lập đơn hàng** từ kết quả.", "Muốn mua của nhiều nhà cung cấp: tích **Cho phép chia kết quả** khi tạo hồ sơ, rồi bấm **Chia cho nhiều NCC** ở bảng so sánh; chọn phương án tính sẵn hoặc tự phân bổ số lượng. Mỗi nhà cung cấp có một đơn hàng riêng.", "Nhà cung cấp từ chối đơn: **hủy đơn**, mở lại hồ sơ chào giá, ở khung **Phần chưa có nhà cung cấp** chọn chuyển cho nhà cung cấp khác (Giám đốc duyệt), mời báo giá bổ sung hoặc không mua nữa." },
                new[] { "Hồ sơ nháp sửa được ở nút **Sửa RFQ**; đã phát hành mà chưa có báo giá thì **Thu hồi để sửa**.", "Mua hàng có thể nhập báo giá thay nhà cung cấp trong trường hợp đặc biệt (Báo giá nhà cung cấp).", "Chia không theo báo giá tốt nhất, hoặc thư mời không nêu trước, thì phải trình Giám đốc. Các đơn cùng hồ sơ được cộng dồn khi xét ngưỡng duyệt." },
                new[] { P("rfqs", "Danh sách hồ sơ chào giá cạnh tranh") }, "/Rfqs", "Mở Chào giá cạnh tranh"),
            S("da", "Chỉ định / mua sắm trực tiếp", "Mua hàng; Giám đốc", "Mua từ một nhà cung cấp theo tờ trình được duyệt.",
                new[] { "Vào **Hồ sơ chào giá chỉ định** → tạo tờ trình từ gói.", "Nhập báo giá của nhà cung cấp, **giá thương thảo**, **lý do chỉ định** và đính kèm file chứng minh.", "Gửi **Giám đốc** duyệt; hệ thống cảnh báo khi nghi **chia nhỏ gói** để chỉ định (nhiều tờ trình cùng nhà cung cấp / nhóm hàng trong thời gian ngắn).", "Được duyệt thì **lập đơn hàng** từ tờ trình." },
                new[] { "Lý do chỉ định phải thuộc các trường hợp được phép; thiếu căn cứ sẽ bị trả lại." },
                new[] { P("direct-award", "Chi tiết một tờ trình chỉ định") }, "/DirectAwards", "Mở Chỉ định"),
            S("tender", "Đấu thầu", "Mua hàng; tổ chuyên gia; Giám đốc", "Tổ chức đấu thầu đầy đủ các bước từ hồ sơ mời thầu đến hợp đồng.",
                new[] { "**Lập kế hoạch và hồ sơ mời thầu (HSMT)**: chèn tiêu chí từ bộ tiêu chí HSDT, chọn tổ chuyên gia, khai báo đấu thầu quốc tế, cho phép liên danh, tỷ lệ thầu phụ tối đa, ưu đãi trong nước. Khi còn nháp, khai **yêu cầu năng lực có cấu trúc** (hợp đồng tương tự, doanh thu, tài chính, nhân sự, thiết bị).", "**Trình duyệt**: hệ thống kiểm tra **mốc thời gian theo luật** (thời gian chuẩn bị HSDT, sửa đổi HSMT, hiệu lực HSDT); không đạt thì bị chặn. Giám đốc duyệt để phát hành.", "**Mời thầu**: nhà cung cấp tải HSMT, hỏi đáp làm rõ và nộp HSDT trên cổng (niêm phong đến giờ mở thầu).", "**Mở thầu & đánh giá**: hợp lệ → năng lực (đối chiếu kê khai tự động) → kỹ thuật → mở giá; nhà thầu không được ưu đãi bị cộng % vào giá xếp hạng.", "**Đàm phán & thẩm định**: đàm phán với nhà thầu xếp hạng 1, lập biên bản; Giám đốc giao thẩm định và phải có báo cáo thẩm định trước khi duyệt.", "**Duyệt kết quả**: công bố kết quả, thời hạn kiến nghị, rồi ký hợp đồng." },
                new[] { "Ở gói xây lắp, dùng **so sánh giá dự thầu theo BOQ** để thấy đơn giá bất thường từng dòng.", "Kết luận đánh giá khác đề xuất của hệ thống phải có **giải trình**." },
                new[] { P("tenders", "Danh sách gói thầu") }, "/Tenders", "Mở Đấu thầu"),
            S("adv", "RFI / RFP, đấu giá ngược, sơ tuyển", "Mua hàng; Giám đốc; nhà cung cấp qua cổng", "Các công cụ nâng cao để tìm giải pháp, ép giá cạnh tranh và có sẵn danh sách nhà cung cấp đủ năng lực.",
                new[] { "**RFI**: gửi bộ câu hỏi khảo sát thị trường; nhà cung cấp trả lời qua cổng.", "**RFP**: câu hỏi có trọng số và giá đề xuất; chấm 0–10 từng câu, điểm quy về 100, chọn **danh sách rút gọn** rồi chuyển thành **RFQ** nháp mời đúng các nhà cung cấp đó.", "**Đấu giá ngược**: lập phiên (giá khởi điểm là trần, bước giá, giờ mở / đóng), mời từ 2 nhà cung cấp; trong phiên mỗi người chỉ thấy hạng và giá của mình; có giá sát giờ đóng thì phiên tự gia hạn.", "**Sơ tuyển**: phát hành tiêu chí, nhà cung cấp đăng ký kèm hồ sơ; chấm đạt / không đạt và trình Giám đốc duyệt danh sách." },
                new[] { "Chọn nhà cung cấp trúng đấu giá sẽ ghi nhận **tiết kiệm = giá khởi điểm − giá trúng**." },
                new[] { P("sourcing", "RFI / RFP"), P("auction", "Phiên đấu giá ngược"), P("prequalification", "Hồ sơ sơ tuyển") }, "/Sourcing", "Mở RFI / RFP"),
        }),

        new("contract", "Hợp đồng và nghiệm thu", "file-check", "Từ kết quả lựa chọn đến hợp đồng đang thực hiện: điều khoản, tiến độ, nghiệm thu, quyết toán và thanh lý.", new[]
        {
            S("contract-create", "Lập và theo dõi hợp đồng", "Nhân viên mua hàng", "Ký hợp đồng với nhà cung cấp được chọn và theo dõi thực hiện.",
                new[] { "Từ kết quả đấu thầu / chào giá / chỉ định, lập **hợp đồng**; kiểm tra giá trị, thời hạn, **đợt thanh toán**, **bảo lãnh**.", "Chèn **điều khoản chuẩn** từ thư viện; sửa nội dung bị đánh dấu khác bản chuẩn phải nêu lý do; hợp đồng thiếu điều khoản bắt buộc bị cảnh báo.", "Theo dõi **nghĩa vụ** hai bên và **KPI / SLA** theo kỳ; dùng **phụ lục** để điều chỉnh khi cần.", "Hợp đồng sắp hết hạn vào **Gia hạn hợp đồng** đúng ngày báo trước để quyết định gia hạn, mời thầu lại hoặc kết thúc.", "Hợp đồng ngoại tệ: khai ngoại tệ, giá trị và tỷ giá khi ký; nhập **Tỷ giá ngoại tệ** theo ngày để xem vị thế." },
                new[] { "Giá trị hợp đồng luôn quy ra VND để tổng hợp." },
                new[] { P("contracts", "Danh sách hợp đồng"), P("contract-details", "Chi tiết hợp đồng") }, "/Contracts", "Mở Hợp đồng"),
            S("acceptance", "Nghiệm thu khối lượng (hợp đồng xây dựng)", "Mua hàng; Giám đốc", "Xác nhận khối lượng hoàn thành từng đợt làm căn cứ thanh toán.",
                new[] { "Hợp đồng có BOQ hiển thị khối lượng **hợp đồng – đã nghiệm thu – còn lại** theo từng dòng.", "Vào **Nghiệm thu** từ hợp đồng → lập biên bản đợt này; **không được vượt** khối lượng hợp đồng.", "**Giám đốc xác nhận**; biên bản đã xác nhận là căn cứ đề nghị thanh toán.", "Khối lượng phát sinh: lập **phụ lục** (giữ khối lượng gốc), có hiệu lực khi Giám đốc duyệt.", "Giá điều chỉnh theo chỉ số: nhập chỉ số công bố của kỳ, Giám đốc duyệt; phần tăng đề nghị thanh toán, phần giảm trừ khi quyết toán." },
                new[] { "Điều khoản mẫu: **giữ lại 5%** bảo hành, **thu hồi tạm ứng** đến 80% giá trị lũy kế." },
                new[] { P("acceptance", "Biên bản nghiệm thu khối lượng") }, "/Acceptances", "Mở Nghiệm thu"),
            S("settle", "Quyết toán, hoàn trả giữ lại và thanh lý", "Mua hàng; Kế toán; Giám đốc", "Đóng hợp đồng đúng trình tự.",
                new[] { "Bấm **Hoàn thành** trên hợp đồng khi nghiệm thu bàn giao xong.", "Vào trang **Quyết toán & thanh lý**: hệ thống tính số còn phải trả = giá trị nghiệm thu + điều chỉnh giá − phạt − giảm trừ − đã chi.", "**Giám đốc duyệt** quyết toán (ký xác nhận); hệ thống lập đề nghị thanh toán phần còn lại.", "Hết bảo hành (hoặc có bảo lãnh bảo hành đủ giá trị) thì lập **hoàn trả tiền giữ lại**.", "Đủ điều kiện (quyết toán đã duyệt, không còn đề nghị chờ chi, đã thu hồi hết tạm ứng, đã hoàn trả giữ lại, đã giải tỏa bảo lãnh) thì **Thanh lý** và in biên bản." },
                new[] { "Còn đề nghị thanh toán chờ chi hoặc điều chỉnh giá chờ duyệt thì chưa lập được quyết toán." },
                new[] { P("settlement", "Trang quyết toán và thanh lý hợp đồng") }),
        }),

        new("order", "Đặt hàng, nhận hàng, hóa đơn và thanh toán", "cart", "Chuỗi thực hiện: đơn hàng → giao nhận → hóa đơn → đối chiếu ba bên → thanh toán.", new[]
        {
            S("po", "Đơn mua hàng (PO)", "Nhân viên mua hàng; Giám đốc", "Đặt hàng chính thức với nhà cung cấp.",
                new[] { "Lập đơn từ kết quả lựa chọn nhà cung cấp, từ hợp đồng (đặt theo đợt, mua theo hợp đồng khung) hoặc từ đề nghị đã duyệt.", "Kiểm tra nhà cung cấp, hàng, số lượng, đơn giá, điều khoản; đơn giá vượt **giá trần** trong bảng giá tiêu chuẩn phải nêu lý do.", "Gửi duyệt; đơn **vượt ngưỡng** chờ Giám đốc duyệt.", "Sau khi duyệt, **gửi nhà cung cấp**; nhà cung cấp xem đơn trên cổng và báo giao hàng. Hệ thống **gửi email** báo đơn mới (và khi đơn điều chỉnh hoặc bị hủy) tới email liên hệ và tài khoản cổng của nhà cung cấp; xem ở khung **Email gửi NCC** của đơn.", "Cần đổi đơn đã gửi: bấm **Điều chỉnh đơn**, sửa số lượng, đơn giá, ngày giao, địa điểm hoặc mở **Thêm mặt hàng mới**, rồi ghi lý do. Nhà cung cấp phải xác nhận lại sau khi điều chỉnh có hiệu lực.", "Nhà cung cấp không giao nốt: ở đơn **Nhận một phần**, nhập lý do rồi bấm **Đóng đơn giao thiếu**. Đơn kết thúc theo số đã nhận và trả lại phần ngân sách chưa dùng." },
                new[] { "Điều chỉnh phải trình Giám đốc khi thêm mặt hàng, tăng đơn giá, đổi giá hàng đã nhận hoặc đã có hóa đơn, vượt ngưỡng duyệt, vượt ngân sách hoặc lùi ngày của đơn đã trễ; các thay đổi khác có hiệu lực ngay.", "Không giảm dưới số đã nhận. Đơn đã nhận đủ chỉ đổi được đơn giá (**Điều chỉnh giá**). Giá theo hợp đồng thì đổi bằng phụ lục; hàng thêm vào đơn theo hợp đồng phải có trong hợp đồng.", "Đổi giá sau khi đã có hóa đơn: trang đơn hàng báo số chênh lệch. Giảm giá thì kế toán ghi nhận **hóa đơn ghi có**; tăng giá thì nhà cung cấp gửi **hóa đơn điều chỉnh tăng** qua cổng, hoặc kế toán ghi nhận.", "Có thể lập đề nghị bổ sung từ màn hình **Tồn kho & đặt hàng lại** (chương 9)." },
                new[] { P("purchase-orders", "Danh sách đơn hàng"), P("po-details", "Chi tiết đơn hàng") }, "/PurchaseOrders", "Mở Đơn mua hàng"),
            S("grn", "Nhận hàng", "Nhân viên mua hàng; thủ kho", "Ghi nhận hàng thực nhận.",
                new[] { "Từ đơn hàng đã gửi nhà cung cấp, vào **Giao nhận hàng** và lập phiếu nhận.", "Lập nhầm thì mở phiếu, nhập lý do và **Hủy phiếu nhận** (bị chặn nếu hàng đã xuất, đã lập hóa đơn hoặc đã kiểm kê).", "Nhập số lượng nhận cho từng dòng; hàng lỗi ghi **số lượng không đạt**, nhà cung cấp sẽ giao bù.", "Lưu phiếu: tồn kho tăng (nếu mặt hàng được theo dõi tồn) và đơn hàng cập nhật số đã nhận.", "Có nhiều kho thì chọn **Kho nhập**; không chọn thì hàng vào kho mặc định." },
                new[] { "Phiếu nhận hàng là một trong ba chứng từ của **đối chiếu ba bên**." },
                new[] { P("grn-details", "Phiếu nhận hàng") }, "/GoodsReceipts", "Mở Giao nhận hàng"),
            S("invoice", "Hóa đơn và đối chiếu ba bên", "Kế toán", "Khớp đơn hàng – phiếu nhận – hóa đơn trước khi thanh toán.",
                new[] { "Vào **Hóa đơn** → tạo từ đơn hàng; hoặc tải **file XML** hóa đơn điện tử để tự điền ký hiệu, số, ngày, dòng hàng, thuế.", "Hệ thống kiểm tra **mã số thuế** người bán (độ dài và chữ số kiểm tra), **chống trùng hóa đơn** và ghép dòng với đơn hàng.", "Kết quả đối chiếu: **khớp** thì đi tiếp; **lệch** (số lượng, giá, thuế) thì xử lý **ngoại lệ** (chỉnh, trả lại, hoặc chấp nhận có lý do)." },
                new[] { "Hệ thống **không xác thực chữ ký số** của hóa đơn XML; cần tra cứu trên cổng của cơ quan thuế." },
                new[] { P("invoice-details", "Hóa đơn và kết quả đối chiếu ba bên") }, "/Invoices", "Mở Hóa đơn"),
            S("pay", "Đề nghị thanh toán và chi", "Kế toán; Giám đốc", "Thanh toán đúng căn cứ và có kiểm soát.",
                new[] { "Lập **Đề nghị thanh toán** theo hóa đơn, theo đợt hợp đồng hoặc theo khối lượng nghiệm thu.", "Hệ thống tự **trừ phạt chậm giao**, **thu hồi tạm ứng** theo lộ trình và **giữ lại bảo hành** theo hợp đồng.", "Gửi Giám đốc duyệt; sau duyệt **ghi nhận đã chi** kèm số chứng từ.", "**Chi theo lô**: chọn các đề nghị đã duyệt chờ chi, **xuất CSV / Excel** nạp vào ngân hàng điện tử; sau khi ngân hàng chi, ghi nhận đã chi cả lô." },
                new[] { "Nhà cung cấp thiếu số tài khoản được liệt kê riêng; nội dung chuyển khoản không dấu, tối đa 140 ký tự." },
                new[] { P("payments", "Danh sách đề nghị thanh toán"), P("payments-bank", "Chi theo lô ngân hàng") }, "/Payments", "Mở Thanh toán"),
        }),

        new("vendors", "Nhà cung cấp, giá và tồn kho", "building", "Quản lý nguồn cung: hồ sơ nhà cung cấp, rủi ro, ngân hàng giá, bảng giá tiêu chuẩn, tồn kho.", new[]
        {
            S("vendor", "Hồ sơ và đánh giá nhà cung cấp", "Nhân viên mua hàng; Kế toán", "Biết nhà cung cấp nào đáng tin và còn đủ hồ sơ.",
                new[] { "**Nhà cung cấp**: xem thông tin, hồ sơ pháp lý (giấy phép, chứng nhận, bảo hiểm…) và hạn hiệu lực; xác minh hồ sơ do nhà cung cấp tự tải lên.", "**Đánh giá nhà cung cấp**: đánh giá định kỳ theo tiêu chí có trọng số, xếp loại A / B / C.", "**Rủi ro nhà cung cấp**: điểm 0–100 từ hồ sơ pháp lý, hiệu quả, giao trễ, mức phụ thuộc và tài chính đã xác minh; mức Cao / Nghiêm trọng được báo.", "**Chứng nhận ESG** (môi trường, an toàn – trách nhiệm xã hội) được theo dõi hạn để tính mua sắm xanh." },
                new[] { "Chỉ tiêu tài chính nhà cung cấp tự kê khai chỉ được tính vào điểm rủi ro sau khi bộ phận mua hàng / kế toán **xác minh**." },
                new[] { P("vendors", "Danh sách nhà cung cấp"), P("vendor-risk", "Rủi ro nhà cung cấp") }, "/Vendors", "Mở Nhà cung cấp"),
            S("price", "Ngân hàng giá và bảng giá tiêu chuẩn", "Nhân viên mua hàng; Giám đốc", "Có căn cứ giá khi lập dự toán và kiểm soát giá mua.",
                new[] { "**Ngân hàng giá**: ghi giá khảo sát, niêm yết, công bố và giá trúng thầu / PO thực tế; xem biến động theo mặt hàng; **Lịch sử giá** cho phép thêm, sửa, xóa từng bản ghi.", "**Bảng giá tiêu chuẩn**: lập giá chuẩn và **giá trần**, trình duyệt; đơn hàng vượt trần phải nêu lý do." },
                new[] { "Ngân hàng giá cũng là nguồn cho phân tích đơn giá theo định mức ở BOQ." },
                new[] { P("price-bank", "Ngân hàng giá"), P("standard-prices", "Bảng giá tiêu chuẩn") }, "/PriceBank", "Mở Ngân hàng giá"),
            S("stock", "Tồn kho và đặt hàng lại", "Nhân viên mua hàng", "Không để thiếu hàng, không tồn thừa.",
                new[] { "Kiểm kê được trên web hoặc ứng dụng điện thoại (**Kiểm kê kho**); điện thoại cũng **chuyển kho** được.", "Phòng ban xin hàng có sẵn qua **Yêu cầu cấp phát từ kho**; trưởng bộ phận duyệt, mua hàng xuất kho theo phiếu.", "**Hàng sắp hết hạn** liệt kê các lô cần xuất trước.", "Vào **Tồn kho & đặt hàng lại**; bật theo dõi cho mặt hàng, đặt **điểm đặt hàng lại**, **tồn an toàn**, lô đặt.", "Mặt hàng chạm điểm đặt hoặc dưới tồn an toàn được tô màu; chọn rồi bấm **Lập đề nghị mua bổ sung** để tạo PR nháp.", "**Dự báo nhu cầu**: dự báo 3 tháng từ xuất kho hoặc đơn mua, đề xuất điểm đặt lại; chỉ khi bấm **Áp dụng** mới đổi chính sách.", "**Kho nhiều điểm**: vào **Kho & kiểm kê** để thêm kho; mỗi pháp nhân có một kho mặc định. Phiếu nhận hàng và xuất kho chọn kho; **Chuyển kho** lập phiếu chuyển hàng giữa hai kho; điểm đặt lại vẫn xét trên tổng các kho.", "**Kiểm kê**: mở đợt cho một kho, đếm từng mặt hàng (nhập số hoặc quét mã vạch bằng máy quét, mỗi lần quét cộng 1), rồi gửi duyệt. Khi đếm không hiện số tồn hệ thống. Chênh lệch được Giám đốc duyệt rồi tự ghi thành điều chỉnh của kho; không chênh lệch thì hoàn tất ngay." },
                new[] { "Dự báo không tính mùa vụ hay kế hoạch dự án.", "Chỉ mặt hàng đã **theo dõi tồn kho** mới có tồn theo kho và kiểm kê được. Điều chỉnh làm tồn âm bị chặn; hàng chưa đếm không bị điều chỉnh.", "Đổi kho mặc định không làm tồn từng kho thay đổi." },
                new[] { P("inventory", "Tồn kho và điểm đặt hàng lại") }, "/Inventory", "Mở Tồn kho"),
        }),

        new("portal", "Cổng nhà cung cấp", "network", "Nhà cung cấp tự làm việc với doanh nghiệp: hồ sơ, báo giá, hồ sơ dự thầu, đơn hàng, hóa đơn. Dùng tài khoản riêng, không lẫn với tài khoản nội bộ.", new[]
        {
            S("portal-start", "Đăng ký, đăng nhập và hồ sơ", "Nhà cung cấp", "Vào cổng và giữ hồ sơ pháp lý còn hiệu lực.",
                new[] { "Mở trang **Cổng nhà cung cấp** (đăng nhập bằng **Email** và mật khẩu); nhà cung cấp mới chọn **Đăng ký**.", "Cập nhật **hồ sơ pháp lý** (giấy phép, chứng nhận) và thông tin tài khoản ngân hàng; hồ sơ được bộ phận mua hàng xác minh.", "Trang chủ cổng liệt kê **lời mời** đang mở: chào giá, đấu thầu, sơ tuyển, RFI / RFP, đấu giá." },
                new[] { "Khi thử nghiệm trên máy của bạn, mở cổng ở **cửa sổ ẩn danh** để không lẫn phiên với tài khoản nội bộ." },
                new[] { P("portal-home", "Trang chủ cổng nhà cung cấp") }, "/Portal", "Mở Cổng nhà cung cấp"),
            S("portal-bid", "Nộp báo giá và hồ sơ dự thầu", "Nhà cung cấp", "Tham gia các lời mời của doanh nghiệp.",
                new[] { "**Báo giá**: mở lời mời chào giá, nhập đơn giá từng dòng, điều kiện giao hàng, **nộp trước hạn**.", "**Đấu thầu**: tải hồ sơ mời thầu, gửi **câu hỏi làm rõ**, nộp **HSDT** (liên danh, thầu phụ, kê khai năng lực); hồ sơ niêm phong đến giờ mở thầu.", "**Đấu giá ngược**: trong phiên, đặt giá thấp hơn giá hiện tại của mình; bạn chỉ thấy hạng và giá của bạn.", "**Sơ tuyển / RFI / RFP**: trả lời câu hỏi, đính kèm hồ sơ." },
                new[] { "Quá hạn không nộp được; cần gia hạn thì liên hệ bộ phận mua hàng." },
                new[] { P("portal-quotes", "Báo giá của nhà cung cấp"), P("portal-tenders", "Các gói thầu đang mời") }, "/PortalQuotes", "Mở Báo giá (cổng)"),
            S("portal-order", "Đơn hàng, giao hàng và hóa đơn", "Nhà cung cấp", "Theo dõi đơn đã nhận và gửi chứng từ giao dịch.",
                new[] { "Vào **Đơn hàng** để xem các đơn đã gửi bạn.", "Bấm **Báo giao hàng** khi xuất hàng; kho doanh nghiệp nhận và đối chiếu.", "Gửi **hóa đơn** theo đơn hàng; xem tình trạng thanh toán.", "Theo dõi **Thông báo công khai** về kết quả đấu thầu." },
                None, new[] { P("portal-orders", "Đơn hàng trên cổng nhà cung cấp") }, "/PortalOrders", "Mở Đơn hàng (cổng)"),
        }),

        new("reports", "Báo cáo và phân tích", "bar-chart", "Số liệu cho người làm và người quản lý: báo cáo cố định, báo cáo tự dựng, phân tích chi tiêu, tiết kiệm, lưu trữ hồ sơ.", new[]
        {
            S("report", "Báo cáo mua sắm và báo cáo động", "Mua hàng; Ban Giám đốc", "Xem tổng hợp và xuất ra Excel.",
                new[] { "**Báo cáo mua sắm**: chọn báo cáo (tổng hợp theo hình thức, nhà cung cấp, phòng ban, tiến độ, **báo cáo năm về lựa chọn nhà thầu**…), chọn thời gian, xem và **Xuất Excel**.", "**Báo cáo động**: tự chọn nguồn dữ liệu, cột, điều kiện lọc và nhóm; lưu để dùng lại.", "**Báo cáo gửi email**: ở màn hình một báo cáo bấm **Gửi email định kỳ** (hoặc vào **Báo cáo gửi email**), chọn tần suất (ngày / tuần / tháng), giờ gửi, kỳ số liệu và phòng ban. Báo cáo được dựng theo quyền và pháp nhân của bạn rồi gửi tới email của bạn kèm tệp Excel; **Gửi thử** để xem ngay." },
                new[] { "Báo cáo năm về lựa chọn nhà thầu gồm số gói, giá gói, giá trúng, tiết kiệm theo hình thức / lĩnh vực, số HSDT, liên danh, kiến nghị, tuân thủ mốc thời gian." },
                new[] { P("reports", "Báo cáo mua sắm"), P("report-builder", "Báo cáo động") }, "/Reports", "Mở Báo cáo mua sắm"),
            S("analytics", "Phân tích chi tiêu và theo dõi tiết kiệm", "Mua hàng; Kế toán; Ban Giám đốc", "Chứng minh giá trị mua sắm và tìm nhóm hàng đáng gom mua.",
                new[] { "**Phân tích chi tiêu**: chi theo nhóm hàng × nhà cung cấp × đơn vị × hình thức; phân loại ABC, mức tập trung nhà cung cấp (HHI), đuôi chi tiêu, chi ngoài hợp đồng; thẻ nhóm hàng gợi ý hành động.", "**Theo dõi tiết kiệm**: bấm **Cập nhật từ các gói** để sinh khoản tiết kiệm = dự toán − giá chọn; có thể thêm khoản thủ công và đặt **chỉ tiêu năm**.", "**Kế toán xác nhận đường cơ sở**: khoản chỉ được tính vào số liệu lãnh đạo khi đã xác nhận; chỉnh đường cơ sở phải nêu căn cứ.", "Khi gói hoàn tất hoặc hợp đồng thanh lý, tiết kiệm chuyển sang **đã thực hiện** theo chi thực tế; chi vượt cơ sở được tách riêng." },
                None, new[] { P("spend-analytics", "Phân tích chi tiêu"), P("savings", "Theo dõi tiết kiệm") }, "/SpendAnalytics", "Mở Phân tích chi tiêu"),
            S("archive", "Lưu trữ hồ sơ", "Mua hàng; Kế toán", "Đóng và xuất trọn bộ hồ sơ gói theo thời hạn lưu trữ.",
                new[] { "Hồ sơ đóng khi gói hoàn tất / hủy và hợp đồng đã thanh lý.", "Theo dõi hạn lưu trữ: **đang lưu / sắp hết / hết hạn**.", "Mở **hồ sơ gói** để xem mục lục và **xuất ZIP** (mục lục, nhật ký từng chứng từ, tệp đính kèm)." },
                new[] { "Thời hạn lưu trữ cấu hình ở Thiết lập → Mốc thời gian theo luật." },
                new[] { P("archive", "Sổ lưu trữ hồ sơ") }, "/Archive", "Mở Lưu trữ hồ sơ"),
        }),

        new("admin", "Quản trị và thiết lập", "settings", "Dành cho Quản trị hệ thống và bộ phận mua hàng: người dùng, phân quyền, ma trận phê duyệt, danh mục, mốc thời gian theo luật, tích hợp.", new[]
        {
            S("users", "Người dùng và phân quyền", "Quản trị hệ thống", "Cấp tài khoản và quyền đúng người, đúng việc.",
                new[] { "**Phân quyền người dùng**: thêm người dùng, chọn vai trò, phòng ban, khóa / mở khóa, đặt lại mật khẩu.", "**Thiết lập phân quyền**: tắt chức năng không cho một vai trò dùng (chỉ thu hẹp, Quản trị luôn đủ quyền).", "**Cơ cấu tổ chức**: khai báo phòng ban và cấp quản lý." },
                new[] { "Không dùng chung tài khoản; mọi thao tác được ghi theo người." },
                new[] { P("users", "Người dùng"), P("org-units", "Cơ cấu tổ chức") }, "/Users", "Mở Người dùng"),
            S("matrix", "Ma trận phê duyệt và hạn mức", "Quản trị hệ thống", "Quy định ai duyệt ở mức giá trị nào.",
                new[] { "Vào **Ma trận phê duyệt**: đặt các ngưỡng giá trị và cấp duyệt cho từng loại chứng từ.", "**Hạn mức & thời gian gói**: đặt hạn mức giá trị và thời gian chuẩn theo lĩnh vực / hình thức để cảnh báo tiến độ.", "**Mốc thời gian theo luật**: số ngày tối thiểu theo quy định đấu thầu, chọn **chặn** hoặc **chỉ cảnh báo**, thời hạn lưu trữ." },
                new[] { "Thay đổi áp dụng cho chứng từ mới; chứng từ đang chờ duyệt giữ cấp đã xác định." },
                new[] { P("approval-settings", "Ma trận phê duyệt") }, "/ApprovalSettings", "Mở Ma trận phê duyệt"),
            S("approval-flows", "Luồng duyệt và tự chuyển cấp", "Quản trị hệ thống", "Tự đặt các bước duyệt đề nghị và đơn hàng theo phòng ban, nhóm hàng, giá trị.",
                new[] { "Vào **Thiết lập → Luồng duyệt**. Bấm **Mẫu đề nghị hai cấp** để có sẵn luồng giống quy tắc mặc định rồi sửa, hoặc **+ Luồng** để làm từ đầu.", "**Phạm vi áp dụng**: chọn pháp nhân, phòng ban, nhóm hàng, khoảng giá trị. Để trống là áp dụng cho tất cả.", "**Các bước duyệt**: chọn người duyệt (trưởng bộ phận, trưởng đơn vị cấp trên, một vai trò hoặc một người). Hai bước **cùng số thứ tự** chạy song song; chọn **Tất cả duyệt** hoặc **Chỉ cần một**.", "**Tự chuyển cấp**: nhập **Hạn (giờ)** và **Quá hạn chuyển cho**. Quá hạn thì người này được giao thêm việc duyệt và nhận thông báo.", "Dùng **Thử luồng** ở cuối trang: nhập phòng ban, nhóm hàng, giá trị để xem chứng từ đi luồng nào và ai duyệt." },
                new[] { "Không khớp luồng nào thì duyệt theo **Ma trận phê duyệt** như cũ.", "Sửa hoặc tắt luồng chỉ ảnh hưởng chứng từ gửi duyệt sau đó.", "Một người từ chối là cả chứng từ bị từ chối; gửi lại thì chạy lại từ bước đầu.", "Hệ thống không tự duyệt thay ai. Chỉ áp dụng cho đề nghị và đơn hàng." },
                Array.Empty<GuideShot>(), "/ApprovalFlows", "Mở Luồng duyệt"),
            S("catalog", "Danh mục dùng chung và thư viện pháp lý", "Quản trị; Mua hàng", "Giữ danh mục thống nhất cho mọi biểu mẫu.",
                new[] { "**Danh mục dùng chung**: lĩnh vực mua sắm, nguồn vốn, loại hợp đồng, tổ triển khai, cơ quan ban hành văn bản…; thêm, đổi tên, ẩn.", "**Hàng hóa & nhóm hàng**: mặt hàng, đơn vị, giá tham khảo; nhóm hàng quyết định loại hàng cụ thể.", "**Thư viện văn bản pháp lý**: tra cứu theo số hiệu, trích yếu, nội dung điều khoản, loại, tình trạng, lĩnh vực; mỗi văn bản có dấu **đã đối chiếu nguồn** (sửa nội dung sẽ xóa dấu)." },
                None, new[] { P("catalogs", "Danh mục dùng chung"), P("legal-library", "Thư viện văn bản pháp lý") }, "/Catalogs", "Mở Danh mục"),
            S("integ", "Tích hợp và kênh thông báo", "Quản trị hệ thống", "Nối hệ thống với ERP, Teams, Zalo, email và hệ thống ngoài.",
                new[] { "**Tích hợp ERP (API)**: cấp khóa truy cập, xem nhật ký gọi.", "**Kênh thông báo ngoài**: dán webhook Teams và token Zalo OA, gắn tên đăng nhập với Zalo user id; dùng **Gửi thử** trước khi bật.", "**Webhook gửi ra**: đăng ký địa chỉ https nhận sự kiện (JSON ký HMAC-SHA256); tự tạm ngưng sau 10 lần lỗi liên tiếp. Khóa ký chỉ hiện **một lần**.", "**Email, thông báo**: máy chủ thư, mẫu thông báo." },
                new[] { "Địa chỉ webhook và token được mã hóa khi lưu." },
                new[] { P("integrations", "Tích hợp ERP và hệ thống ngoài") }, "/Integrations", "Mở Tích hợp"),
            S("sample", "Dữ liệu mẫu và kịch bản nghiệp vụ", "Quản trị; mọi người dùng", "Học hệ thống bằng dữ liệu thật mà không ảnh hưởng số liệu thật.",
                new[] { "Quản trị vào **Dữ liệu mẫu** để nạp hoặc xóa bộ dữ liệu mẫu (số hiệu bắt đầu bằng **MAU-**).", "Mọi người dùng vào **Kịch bản nghiệp vụ** (Thiết lập): mỗi luồng gồm các bước, ai làm (tài khoản mẫu) và liên kết mở thẳng chứng từ ở đúng bước đó." },
                new[] { "Không nạp dữ liệu mẫu vào hệ thống đang chạy thật; nếu đã nạp thì xóa trước khi vận hành chính thức." },
                new[] { P("walkthrough", "Kịch bản nghiệp vụ: các luồng, bước và tài khoản mẫu") }, "/Walkthrough", "Mở Kịch bản nghiệp vụ"),
        }),

        new("faq", "Tình huống thường gặp", "shield-check", "Những thắc mắc hay gặp khi sử dụng và cách xử lý.", new[]
        {
            S("faq-1", "Hỏi đáp nhanh", "Mọi người dùng", "Tra nhanh khi gặp vướng mắc.",
                new[] { "**Không thấy chức năng trong menu?** Vai trò của bạn chưa được cấp quyền; nhờ Quản trị kiểm tra ở Thiết lập phân quyền.", "**Báo không có quyền?** Chứng từ thuộc phòng khác hoặc chức năng bị tắt cho vai trò của bạn.", "**Không gửi duyệt / trình duyệt được?** Đọc thông báo đỏ phía trên: thường do thiếu thông tin bắt buộc, vi phạm mốc thời gian theo luật hoặc gói rủi ro cao chưa nêu biện pháp kiểm soát.", "**Đề nghị bị trả lại?** Mở nhật ký xem ý kiến người duyệt, sửa rồi gửi lại.", "**Không sửa được chứng từ?** Chứng từ đã duyệt / đã đóng bị khóa; dùng phụ lục hoặc điều chỉnh theo quy trình.", "**Hóa đơn bị lệch ba bên?** Xử lý ngoại lệ trong chi tiết hóa đơn (chỉnh, trả lại hoặc chấp nhận có lý do).", "**Nhà cung cấp không nộp được báo giá?** Kiểm tra hạn nộp, trạng thái hồ sơ pháp lý và lời mời có đúng nhà cung cấp.", "**Xuất Excel báo quá nhiều dòng?** Thu hẹp bộ lọc thời gian hoặc điều kiện rồi xuất lại.", "**Quên mật khẩu?** Nhờ Quản trị đặt lại mật khẩu." },
                new[] { "Gặp lỗi không rõ, chụp màn hình và ghi lại số chứng từ, thời điểm để Quản trị tra **Nhật ký thay đổi dữ liệu**." },
                Array.Empty<GuideShot>()),
            S("faq-glossary", "Thuật ngữ", "Mọi người dùng", "Hiểu các chữ viết tắt trong hệ thống.",
                new[] { "**PR**: đề nghị mua hàng. **PO**: đơn mua hàng. **GRN**: phiếu nhận hàng.", "**KHLCNT**: kế hoạch lựa chọn nhà cung cấp (nhà thầu). **HSMT**: hồ sơ mời thầu. **HSDT**: hồ sơ dự thầu.", "**RFQ**: yêu cầu báo giá (chào hàng cạnh tranh). **RFI**: yêu cầu thông tin. **RFP**: yêu cầu đề xuất.", "**BOQ**: bảng khối lượng và dự toán. **SLA / KPI**: cam kết / chỉ số chất lượng dịch vụ.", "**Đối chiếu ba bên**: khớp đơn hàng – phiếu nhận – hóa đơn. **ESG**: môi trường – xã hội – quản trị." },
                None, Array.Empty<GuideShot>()),
        }),
    };
}
