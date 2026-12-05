namespace EProcurement.Web.Infrastructure;

/// <summary>Chương hướng dẫn kiểm soát gian lận: đổi tài khoản NCC, khai báo lợi ích, phân tách nhiệm vụ, phát hiện bất thường</summary>
public static partial class GuideContent
{
    private static GuideChapter Controls() => new("controls", "Kiểm soát gian lận và tuân thủ", "shield-check",
        "Bốn lớp kiểm soát chống giả mạo nhà cung cấp, xung đột lợi ích, một người làm nhiều khâu xung khắc và các giao dịch bất thường. Đọc chương này nếu bạn xác minh, phê duyệt, kiểm toán nội bộ hoặc quản trị hệ thống.", new[]
        {
            new GuideSection("bank-change", "Đổi tài khoản ngân hàng của nhà cung cấp", "Nhà cung cấp (cổng); Nhân viên mua hàng; Giám đốc, Kế toán",
                "Chặn kẻ giả danh nhà cung cấp đổi số tài khoản để chuyển tiền sai nơi. Số tài khoản không còn sửa trực tiếp ở đâu cả – mọi thay đổi phải qua ba bước độc lập.",
                new[]
                {
                    "**Bước 1 – Đề nghị.** Nhà cung cấp vào **Cổng NCC → Hồ sơ công ty → Đổi tài khoản ngân hàng**, nhập ngân hàng và số tài khoản mới, đính kèm giấy xác nhận của ngân hàng rồi **Gửi đề nghị**. Nhân viên mua hàng cũng có thể lập hộ ở **Nhà cung cấp → Đổi** (bên cạnh số tài khoản).",
                    "**Bước 2 – Gọi lại xác minh.** Một nhân viên mua hàng **khác người lập** mở **Nguồn cung → Đổi tài khoản NCC**, vào đề nghị, gọi tới số điện thoại **đã có sẵn trong hồ sơ** (không dùng số ghi trong đề nghị hay email), hỏi người nghe máy có đúng NCC đề nghị không, rồi ghi họ tên và kết quả vào ô xác minh và bấm **Xác nhận đã xác minh**.",
                    "**Bước 3 – Phê duyệt có ký.** **Giám đốc hoặc Kế toán** (khác người lập và người xác minh) xem giấy ngân hàng, cảnh báo trùng tài khoản, bấm **Duyệt & áp dụng** hoặc **Từ chối**, nhập lại mật khẩu để ký. Khi duyệt, tài khoản mới mới được áp vào hồ sơ NCC.",
                    "Sau khi áp dụng, các khoản chi cho NCC bị **tạm giữ vài ngày** trong **Chi theo lô**: đề nghị hiện ở mục cần xử lý với lý do \"Tài khoản NCC vừa đổi – tạm giữ chi đến …\"."
                },
                new[]
                {
                    "Trong lúc đề nghị chưa duyệt, **tài khoản cũ vẫn được dùng** – không gián đoạn chi trả.",
                    "Nếu tài khoản mới **trùng tài khoản của NCC khác**, hệ thống đánh dấu đỏ và người duyệt bắt buộc ghi ý kiến giải trình.",
                    "Mỗi NCC chỉ có **một đề nghị đang xử lý** tại một thời điểm. Người lập hoặc Quản trị hủy được khi chưa có quyết định.",
                    "Thời gian tạm giữ đặt bằng cấu hình `Procurement:BankChangeHoldDays` (mặc định 3 ngày; 0 là không giữ)."
                },
                Array.Empty<GuideShot>(), "/VendorBankChanges", "Mở Đổi tài khoản NCC") with
            {
                Statuses = new[]
                {
                    "Chờ xác minh|Vừa gửi, chưa ai gọi lại|Nhân viên mua hàng khác người lập gọi lại và ghi kết quả",
                    "Chờ phê duyệt|Đã gọi lại xác minh|Giám đốc / Kế toán duyệt hoặc từ chối (ký bằng mật khẩu)",
                    "Đã áp dụng|Tài khoản mới đã vào hồ sơ NCC|Khoản chi bị tạm giữ trong thời gian cấu hình",
                    "Từ chối|Không duyệt (nghi giả mạo, thiếu giấy tờ…)|NCC gửi lại đề nghị mới nếu cần",
                    "Đã hủy|Người lập hoặc Quản trị hủy|—",
                },
                Rules = new[]
                {
                    "Người đề nghị **không** được tự xác minh; người xác minh **không** được duyệt; người duyệt phải là Giám đốc hoặc Kế toán.",
                    "Ghi chú xác minh phải đủ rõ (tối thiểu 10 ký tự): số đã gọi, người nghe máy, xác nhận.",
                    "Bắt buộc đính kèm giấy xác nhận tài khoản của ngân hàng; số tài khoản gồm 6–20 chữ và số.",
                    "Người có khai báo quan hệ lợi ích với NCC đó không xác minh hoặc duyệt được đề nghị của NCC đó.",
                },
                Example = new[]
                {
                    "Nạp **Dữ liệu mẫu**; đăng nhập `buyer2`, mở **Đổi tài khoản NCC**, chọn đề nghị **Chờ xác minh**.",
                    "Ghi kết quả gọi lại rồi xác nhận; đổi sang tài khoản `director` hoặc `ketoan.tt`, mở đề nghị **Chờ phê duyệt**, nhập mật khẩu và duyệt.",
                    "Mở **Hợp đồng & thanh toán → Đề nghị thanh toán → Chi theo lô**: khoản chi của NCC vừa đổi bị tạm giữ.",
                },
                Trouble = new[]
                {
                    "Nút xác minh không hiện|Bạn là người lập đề nghị, hoặc không thuộc bộ phận mua hàng – nhờ người khác.",
                    "Không duyệt được vì \"Người xác minh không được đồng thời phê duyệt\"|Nhờ người thứ ba (Giám đốc hoặc Kế toán khác) duyệt.",
                    "Khoản chi bị giữ nhưng cần chi gấp|Hết thời gian tạm giữ mới xuất file chi; không có đường tắt – đây là chủ ý của kiểm soát.",
                }
            },
            new GuideSection("conflict", "Khai báo quan hệ lợi ích", "Mọi người dùng nội bộ; Quản trị, Giám đốc xem toàn bộ",
                "Người có quan hệ (người thân, cổ phần, làm việc, lợi ích tài chính) với một nhà cung cấp khai báo để hệ thống không giao cho họ xử lý chứng từ của NCC đó.",
                new[]
                {
                    "Mở **Danh mục → Khai báo lợi ích → Khai báo mới**, chọn nhà cung cấp, loại quan hệ, mô tả cụ thể (ít nhất 5 ký tự), bấm **Ghi nhận**. Quản trị hoặc Giám đốc khai báo hộ được cho người khác.",
                    "Từ lúc ghi nhận, bạn **không** duyệt, chọn hay xác minh được chứng từ của NCC đó: đơn hàng, chỉ định thầu, kết quả đấu thầu, kết quả chào hàng, đấu giá, hợp đồng, phụ lục, quyết toán, điều chỉnh giá, hóa đơn, thanh toán, sơ tuyển, đổi tài khoản.",
                    "**Trong đấu thầu**, thành viên tổ chuyên gia mở **Phiếu chấm** và khai báo theo **từng nhà thầu** trước khi chấm: đánh dấu nhà thầu có quan hệ, chọn loại quan hệ, mô tả. Bạn tự động không chấm hồ sơ dự thầu đó, Giám đốc được báo, khai báo được lưu vào sổ lợi ích.",
                    "Chấm dứt khai báo (hết quan hệ): chỉ **Quản trị hoặc Giám đốc**, bắt buộc ghi lý do; không ai tự chấm dứt khai báo của chính mình."
                },
                new[]
                {
                    "Khi một thành viên bị loại khỏi chấm một nhà thầu, kết quả đánh giá chỉ đòi điểm của các thành viên **còn lại**, kèm ghi chú số thành viên độc lập. Nếu còn ít hơn tối thiểu của tổ chuyên gia, bổ sung thành viên.",
                    "Khai báo là cam kết trung thực: khai thiếu hoặc sai là vi phạm kỷ luật; hệ thống chỉ chặn được các quan hệ đã khai."
                },
                Array.Empty<GuideShot>(), "/ConflictInterests", "Mở Khai báo lợi ích") with
            {
                Fields = new[]
                {
                    "Nhà cung cấp|NCC mà bạn có quan hệ|Chọn trong danh sách NCC",
                    "Loại quan hệ|Người thân, sở hữu / góp vốn, làm việc (12 tháng), lợi ích tài chính, khác|Chọn đúng bản chất",
                    "Mô tả|Nêu cụ thể: ai, vai trò, tỷ lệ sở hữu…|Tối thiểu 5 ký tự",
                    "Nguồn|Tự khai báo, khai báo hộ hoặc gói thầu phát sinh|Hệ thống tự ghi",
                },
                Rules = new[]
                {
                    "Một người chỉ có một khai báo đang hiệu lực cho mỗi nhà cung cấp.",
                    "Khai báo trong gói thầu tự động chặn chấm điểm nhà thầu đó và ghi vào nhật ký gói thầu.",
                },
                Trouble = new[]
                {
                    "Báo \"Bạn đã khai báo quan hệ lợi ích với … – không được xử lý\"|Chuyển chứng từ cho người khác; nếu khai báo đã hết hiệu lực, nhờ Quản trị hoặc Giám đốc chấm dứt khai báo.",
                    "Không thấy nút chấm dứt|Chỉ Quản trị và Giám đốc có; bật **Xem toàn bộ** để thấy khai báo của người khác.",
                }
            },
            new GuideSection("sod", "Phân tách nhiệm vụ (SoD)", "Quản trị cấu hình; Giám đốc, Kế toán xem báo cáo",
                "Một người không được giữ hai khâu xung khắc của cùng một giao dịch (mua – nhận – trả tiền). Mỗi quy tắc chọn Tắt, Cảnh báo hoặc Chặn.",
                new[]
                {
                    "Mở **Báo cáo → Phân tách nhiệm vụ (SoD)**. Bảng đầu liệt kê 7 quy tắc kèm số vi phạm trong kỳ.",
                    "Quản trị chọn chế độ từng quy tắc rồi bấm **Lưu ma trận**: **Tắt** (không kiểm tra), **Cảnh báo** (cho làm nhưng ghi vào báo cáo), **Chặn** (không cho thực hiện thao tác).",
                    "Bấm tên một quy tắc để lọc báo cáo vi phạm; chọn khoảng thời gian; bấm **Xuất Excel** gửi kiểm toán nội bộ.",
                    "Mỗi dòng vi phạm có số chứng từ bấm mở được, người vi phạm, ngày và chi tiết."
                },
                new[]
                {
                    "Mặc định mọi quy tắc ở **Cảnh báo** để không làm gãy quy trình đang chạy. Nên chuyển sang **Chặn** sau khi rà soát báo cáo và bổ sung đủ nhân sự cho từng khâu.",
                    "Doanh nghiệp nhỏ một người kiêm nhiều việc có thể để Cảnh báo cho các quy tắc đó và bù bằng rà soát định kỳ.",
                },
                Array.Empty<GuideShot>(), "/Sod", "Mở Phân tách nhiệm vụ") with
            {
                Fields = new[]
                {
                    "Người lập PO ≠ người duyệt PO|Không tự duyệt đơn hàng mình lập|Chặn được ở thao tác duyệt PO",
                    "Người lập PO ≠ người nhận hàng|Chống nhận hàng khống|Chặn được ở thao tác nhận hàng",
                    "Người nhận hóa đơn ≠ người nhận hàng|Chỉ ghi vào báo cáo|Không chặn được",
                    "Người nhận hàng ≠ người duyệt thanh toán|Người ký nhận không duyệt tiền cho đơn đó|Chặn được ở thao tác duyệt thanh toán",
                    "Người đề nghị ≠ người duyệt thanh toán|Không tự đề nghị – tự duyệt|Chặn được ở thao tác duyệt thanh toán",
                    "Người duyệt ≠ người chi tiền|Người duyệt không trực tiếp ghi nhận chi|Chặn được ở ghi nhận chi (từng khoản và theo lô)",
                },
                Statuses = new[]
                {
                    "Tắt|Quy tắc không được kiểm tra|—",
                    "Cảnh báo|Cho thực hiện, ghi vào báo cáo vi phạm|Kiểm toán rà soát định kỳ",
                    "Chặn|Hệ thống không cho thực hiện|Chuyển cho người khác xử lý",
                },
                Rules = new[]
                {
                    "Người lập PO được xác định là người ghi nhật ký đầu tiên của đơn hàng.",
                    "Quy tắc \"Người nhận hóa đơn ≠ người nhận hàng\" chỉ ở Tắt hoặc Cảnh báo.",
                },
                Trouble = new[]
                {
                    "Báo \"Phân tách nhiệm vụ: … đang ở chế độ chặn\"|Nhờ người khác thực hiện; hoặc Quản trị hạ quy tắc xuống Cảnh báo nếu doanh nghiệp chưa đủ nhân sự.",
                    "Báo cáo không có vi phạm dù biết có|Tăng số tháng; báo cáo chỉ xét chứng từ lập trong kỳ và đơn hàng có nhật ký.",
                }
            },
            new GuideSection("anomaly", "Phát hiện bất thường", "Nhân viên mua hàng, Giám đốc, Kế toán; Giám đốc, Kế toán, Quản trị rà soát",
                "Hệ thống tự quét dữ liệu tìm dấu hiệu rủi ro gian lận để người có trách nhiệm rà soát. Đây là dấu hiệu, chưa phải kết luận vi phạm.",
                new[]
                {
                    "Mở **Báo cáo → Phát hiện bất thường**; chọn thời gian (3 tháng đến 5 năm), lọc theo mức hoặc loại.",
                    "Bấm tiêu đề để mở chứng từ liên quan, đọc chi tiết bên dưới tiêu đề.",
                    "Người rà soát (Giám đốc, Kế toán, Quản trị) nhập **kết quả rà soát** rồi chọn **Không vi phạm** hoặc **Có vi phạm**. Dấu hiệu đã rà soát biến mất khỏi danh sách (bật **Hiện cả đã rà soát** để xem lại) và không bị báo lại.",
                    "Chọn **Có vi phạm** sẽ báo Giám đốc để xử lý tiếp. **Xuất Excel** để lưu hồ sơ.",
                    "Bật cảnh báo **Dấu hiệu bất thường mới** ở **Thiết lập → Cảnh báo**: hệ thống gửi thông báo cho Giám đốc và Kế toán mỗi khi xuất hiện dấu hiệu nghiêm trọng chưa rà soát."
                },
                new[]
                {
                    "Người mua **không** tự rà soát dấu hiệu của chính mình: nút rà soát chỉ có với Giám đốc, Kế toán và Quản trị.",
                    "Ngưỡng \"sát ngưỡng duyệt\" và \"chia nhỏ\" lấy từ ngưỡng duyệt đơn hàng trong cấu hình hệ thống.",
                },
                Array.Empty<GuideShot>(), "/Anomalies", "Mở Phát hiện bất thường") with
            {
                Fields = new[]
                {
                    "Chia nhỏ đơn hàng dưới ngưỡng duyệt|Cùng người lập, cùng NCC, trong 7 ngày, mỗi PO dưới ngưỡng nhưng tổng vượt|Nghiêm trọng",
                    "Đơn hàng dồn sát dưới ngưỡng|Từ 3 PO của một người ở mức 90–100% ngưỡng|Cảnh báo",
                    "NCC dùng chung thông tin|Trùng số tài khoản, điện thoại, email (nghiêm trọng) hoặc địa chỉ (cảnh báo); so khớp bỏ dấu và ký tự phân cách|Nghiêm trọng / Cảnh báo",
                    "Giá chào giống hệt nhau|Từ 2 NCC trong cùng một đợt chào cùng giá|Nghiêm trọng",
                    "Giá chào sát nhau bất thường|Từ 3 giá chênh nhau dưới 0,5%|Cảnh báo",
                    "Người mua tập trung vào một NCC|Từ 6 PO, từ 70% dồn vào một NCC (khi hệ thống có từ 3 NCC có đơn)|Cảnh báo",
                    "NCC mới tạo nhận đơn lớn|PO từ ngưỡng duyệt trở lên cho NCC tạo chưa quá 30 ngày|Cảnh báo",
                },
                Statuses = new[]
                {
                    "Chưa rà soát|Dấu hiệu mới|Người có thẩm quyền xem và ghi kết quả",
                    "Không vi phạm|Đã rà soát, có lý do hợp lý|Ẩn khỏi danh sách, không báo lại",
                    "Có vi phạm|Xác nhận vi phạm|Giám đốc được báo để xử lý",
                },
                Example = new[]
                {
                    "Nạp **Dữ liệu mẫu**; mở **Phát hiện bất thường** (tài khoản `director`).",
                    "Thấy ba PO chia nhỏ mua cùng một NCC, hai NCC dùng chung điện thoại và tài khoản, và một đơn lớn của NCC mới tạo.",
                    "Mở dấu hiệu chia nhỏ, đọc ba PO, ghi kết quả rà soát và chọn **Có vi phạm**.",
                },
                Trouble = new[]
                {
                    "Không thấy nút rà soát|Chỉ Giám đốc, Kế toán, Quản trị có quyền rà soát.",
                    "Một dấu hiệu quay lại sau khi đã rà soát|Nội dung dấu hiệu thay đổi (thêm PO mới vào cụm) nên được tính là dấu hiệu mới – rà soát lại.",
                }
            },
        });
}
