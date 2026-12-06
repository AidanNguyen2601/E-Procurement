namespace EProcurement.Web.Infrastructure;

/// <summary>Chương hướng dẫn vận hành thực tế: nhập dữ liệu nền từ Excel, bàn giao khi nhân sự thay đổi, mật khẩu và phiên đăng nhập, xuất bút toán kế toán, công nợ cho nhà cung cấp, kiểm thử và đo hiệu năng</summary>
public static partial class GuideContent
{
    private static GuideChapter GoLive() => new("go-live", "Đưa vào vận hành", "database",
        "Nhập dữ liệu nền từ Excel, bàn giao công việc khi nhân sự thay đổi, chính sách mật khẩu, xuất bút toán sang kế toán, công nợ cho nhà cung cấp, kiểm thử và đo hiệu năng.",
        new[]
        {
            new GuideSection("data-import", "Nhập dữ liệu nền từ Excel", "Mua hàng (NCC, hàng hóa); Quản trị / Giám đốc (ngân sách)",
                "Đưa danh sách nhà cung cấp, hàng hóa và ngân sách năm từ file Excel vào hệ thống một lần, có kiểm tra từng dòng trước khi ghi.",
                new[]
                {
                    "Mở **Danh mục → Nhập dữ liệu từ Excel**. Mỗi loại dữ liệu có thẻ riêng; bấm **Tải file mẫu (.xlsx)** để lấy file đúng cột, dòng ví dụ và ghi chú cột bắt buộc.",
                    "Điền dữ liệu vào file mẫu (xóa dòng ví dụ). Tên cột có thể viết không dấu hoặc tên gần giống (ví dụ MST, DVT) – hệ thống nhận diện dòng tiêu đề kể cả khi phía trên có dòng tiêu đề tự do.",
                    "Chọn file rồi bấm **Kiểm tra (chưa ghi)**: bảng kết quả liệt kê từng dòng là **Hợp lệ**, **Đã có** (trùng dữ liệu sẵn có – bỏ qua) hoặc **Lỗi** kèm lý do cụ thể. Dòng lỗi xếp lên đầu.",
                    "Sửa file theo các lỗi, kiểm tra lại cho tới khi sạch, rồi bấm **Nhập**. Mặc định nếu còn dòng lỗi thì **không ghi dòng nào**; chọn **Bỏ qua dòng lỗi** nếu muốn nhập các dòng đạt và xử lý dòng lỗi sau.",
                    "Nhà cung cấp nhập vào ở trạng thái **Chờ thẩm định**; Quản trị / Giám đốc có thể chọn **Đặt «Đã phê duyệt»** cho nhà cung cấp đang giao dịch. Nhóm hàng ghi theo mã hoặc tên, nhiều nhóm cách nhau dấu chấm phẩy.",
                },
                new[]
                {
                    "Tối đa 5.000 dòng và 8 MB mỗi lần; chỉ nhận .xlsx. Mã số thuế bị Excel bỏ số 0 đầu (9 số) được tự bù và có cảnh báo. Số nhận cả kiểu Việt (1.250.000) lẫn Anh (1,250,000).",
                    "Chỉ **thêm mới**: dòng trùng (mã số thuế của NCC, mã hàng, năm + phòng ban + nhóm của ngân sách) bị bỏ qua, không ghi đè. Sửa dữ liệu đã có tại màn hình tương ứng.",
                    "Phòng ban của ngân sách phải đúng tên trong Danh mục dùng chung; nhập ngân sách chỉ dành cho Quản trị và Giám đốc. Mọi bản ghi mới nằm trong Nhật ký thay đổi dữ liệu như thao tác thường.",
                    "Chưa có nhập hàng loạt cho hợp đồng, đơn hàng hay tồn kho đầu kỳ.",
                },
                new[] { new GuideShot("import-index", "Ba loại dữ liệu nhập được, tải file mẫu"), new GuideShot("import-result", "Kết quả kiểm tra từng dòng trước khi ghi") }, "/DataImport", "Mở nhập dữ liệu"),
            new GuideSection("handover", "Bàn giao công việc khi nhân sự thay đổi", "Quản trị hệ thống",
                "Khi một người nghỉ việc hoặc chuyển vị trí: khóa tài khoản, thu hồi ủy quyền và chuyển chứng từ còn mở cho người khác.",
                new[]
                {
                    "Ở **Phân quyền người dùng**, bỏ chọn **Đang hoạt động** của người nghỉ việc rồi lưu. Hệ thống **ngắt phiên đăng nhập** đang mở của họ (trong vòng khoảng 30 giây), thu hồi mọi **ủy quyền duyệt** liên quan, và chuyển thẳng tới trang bàn giao nếu họ còn việc dở.",
                    "Mở **Thiết lập → Bàn giao công việc**: đầu trang liệt kê tài khoản **đã khóa nhưng còn việc dở**; hoặc chọn một người bất kỳ (ví dụ khi chuyển phòng) để xem việc đang mở của họ.",
                    "Trang chi tiết đếm theo nhóm: đề nghị mua hàng, gói mua sắm, gói thầu, yêu cầu báo giá, đơn hàng chưa nhận đủ, hồ sơ chỉ định thầu, đấu giá, RFI/RFP, nghĩa vụ hợp đồng, đơn vị mà người đó làm trưởng. Chọn các nhóm cần chuyển, chọn **người nhận** rồi **Bàn giao**.",
                    "Người nhận được thông báo kèm số lượng; từng thay đổi người phụ trách ghi trong Nhật ký thay đổi dữ liệu.",
                },
                new[]
                {
                    "Một người nhận phải đang hoạt động và có quyền ở pháp nhân của chứng từ (hoặc là tài khoản cấp tập đoàn); chứng từ của pháp nhân người nhận không có quyền sẽ **không chuyển** và được báo lại.",
                    "Chứng từ ở pháp nhân khác pháp nhân đang chọn chỉ chuyển được khi chuyển sang pháp nhân đó (hoặc xem hợp nhất với tài khoản cấp tập đoàn); trang hiển thị cột riêng cho số này.",
                    "Cảnh báo đỏ khi người bị khóa là **người duy nhất đang hoạt động giữ vai trò** đó (ví dụ Giám đốc): chứng từ chờ duyệt theo vai trò sẽ kẹt cho tới khi có người thay.",
                    "Đổi vai trò của người dùng cũng bắt họ đăng nhập lại để quyền mới có hiệu lực ngay.",
                },
                new[] { new GuideShot("handover", "Việc đang mở của một người dùng và biểu mẫu bàn giao") }, "/Handover", "Mở bàn giao công việc"),
            new GuideSection("password-policy", "Mật khẩu và phiên đăng nhập", "Mọi người dùng; Quản trị",
                "Chính sách mật khẩu khi đặt hoặc đổi và việc khóa tài khoản có hiệu lực ngay.",
                new[]
                {
                    "Khi đổi mật khẩu (người dùng nội bộ, nhà cung cấp tự đăng ký hoặc đổi trên cổng) và khi quản trị đặt mật khẩu: tối thiểu **10 ký tự**, có ít nhất **3 trong 4 nhóm** (chữ thường, chữ hoa, chữ số, ký hiệu).",
                    "Không được chứa tên đăng nhập hoặc phần đầu email, không nằm trong danh sách mật khẩu phổ biến (kể cả dạng thêm đuôi số như Password2025), không chỉ lặp vài ký tự và phải khác mật khẩu hiện tại. Các lỗi hiện trên ô nhập.",
                    "Đăng nhập sai 5 lần thì tài khoản bị khóa tạm 15 phút; có xác thực hai lớp (2FA) và đăng nhập một lần (SSO) tùy chọn trong **Bảo mật** của tài khoản.",
                },
                new[]
                {
                    "Chính sách chỉ áp khi **đặt hoặc đổi** mật khẩu, không áp khi đăng nhập; tài khoản mẫu (Abc@123) vẫn vào được và nên đổi trước khi dùng thật.",
                    "Hệ thống không bắt đổi mật khẩu định kỳ; hết hạn sau 8 giờ không hoạt động. Không có kiểm tra mật khẩu đã lộ trên internet.",
                },
                new[] { new GuideShot("password-hint", "Gợi ý chính sách mật khẩu khi đổi") }, "/Account/ChangePassword", "Đổi mật khẩu"),
            new GuideSection("accounting-export", "Xuất bút toán kế toán", "Kế toán",
                "Đưa hóa đơn, chi tiền và hóa đơn ghi có sang phần mềm kế toán thành bút toán dạng cặp Nợ / Có, không xuất trùng.",
                new[]
                {
                    "Mở **Mua hàng → Xuất bút toán kế toán**, chọn khoảng ngày (mặc định từ đầu tháng) và bấm **Xem trước**: thẻ đầu trang đếm hóa đơn, chi tiền, hóa đơn ghi có chưa xuất và tổng tiền; bảng dưới là các dòng bút toán.",
                    "**Hóa đơn** (đã khớp, đã đề nghị chi hoặc đã chi, theo ngày hóa đơn): Nợ hàng / chi phí theo nhóm hàng + Nợ GTGT đầu vào / Có phải trả NCC. **Chi tiền** (đã chi, theo ngày chi): Nợ phải trả NCC / Có tiền gửi, thu nhập khác (phạt), thu nhập tài chính (chiết khấu thanh toán sớm), thuế nhà thầu và TNCN khấu trừ. **Hóa đơn ghi có**: Nợ phải trả / Có hàng và GTGT.",
                    "Khối **Tài khoản kế toán** (bên phải) đặt các tài khoản và ánh xạ nhóm hàng → tài khoản chi phí (mỗi dòng **MÃ NHÓM=TÀI KHOẢN**, ví dụ VPP=6422). Mặc định theo Thông tư 200.",
                    "Bấm **Chốt & tải Excel** hoặc **CSV**: hệ thống tạo **đợt xuất** (KT-năm-số), đánh dấu từng chứng từ nên lần sau không xuất lại. Bảng **Các đợt đã xuất** cho tải lại đúng nội dung của đợt cũ.",
                },
                new[]
                {
                    "Chứng từ không lập được bút toán (tổng ≠ tiền hàng + thuế, dòng hóa đơn lệch tiền hàng quá 1%, số âm) hiện ở khung cảnh báo và bị bỏ qua, không chặn các chứng từ khác.",
                    "Khoản trừ tạm ứng, trừ hóa đơn ghi có và giữ lại bảo hành không có bút toán riêng vì đã nằm trên tài khoản phải trả NCC; cách ghi này **kế toán trưởng cần xác nhận**, cùng các tài khoản mặc định.",
                    "Đây là định dạng bút toán chung, **chưa kiểm thử với MISA, Fast hay SAP cụ thể**: khi nhập vào phần mềm kế toán cần ánh xạ cột. CSV là UTF-8 có BOM, ngày dd/MM/yyyy.",
                },
                new[] { new GuideShot("accounting", "Xem trước bút toán, đợt đã xuất và cấu hình tài khoản") }, "/Accounting", "Mở xuất bút toán"),
            new GuideSection("vendor-payments", "Công nợ và thanh toán trên cổng nhà cung cấp", "Nhà cung cấp",
                "Nhà cung cấp tự xem hóa đơn đã gửi, hạn thanh toán, khoản đã chi và hóa đơn ghi có mà không phải hỏi kế toán.",
                new[]
                {
                    "Trên cổng, mở **Công nợ & thanh toán**: ba thẻ cho thấy số chưa thanh toán, phần quá hạn và số đã nhận trong năm.",
                    "Bảng **Hóa đơn** hiện hạn thanh toán, quá hạn (đỏ) và tình trạng: đã nhận / đã khớp / đang đối chiếu / đang xử lý thanh toán / đã thanh toán kèm ngày chi.",
                    "Bảng **Các khoản đã / đang chi** hiện số tiền thực nhận, số UNC và ngày chi; bảng bên cạnh liệt kê hóa đơn ghi có đã giảm trừ.",
                },
                new[]
                {
                    "Chỉ thấy dữ liệu của chính nhà cung cấp mình; số liệu theo hệ thống bên mua, chênh lệch thì liên hệ mua hàng hoặc kế toán.",
                    "Hóa đơn bị từ chối không hiện. Số thực nhận đã trừ phạt, tạm ứng, giữ lại, chiết khấu thanh toán sớm và thuế khấu trừ (nếu có).",
                },
                new[] { new GuideShot("portal-payments", "Công nợ và thanh toán của nhà cung cấp") }, "/PortalPayments", "Mở công nợ (cổng NCC)"),
            new GuideSection("glossary", "Từ viết tắt và quy trình sử dụng", "Mọi người dùng",
                "Tra cứu nghĩa các từ viết tắt (PR, PO, RFQ, GRN, HSMT, MST…) và các bước dùng từng khái niệm trong hệ thống.",
                new[]
                {
                    "Mở **Từ viết tắt & quy trình** ở menu **Thiết lập** hoặc ở menu tài khoản (góc trên bên phải) – người dùng nào cũng thấy được.",
                    "Tab **Từ viết tắt**: gõ vào ô tìm kiếm (không cần gõ dấu, gõ nghĩa hoặc việc cần làm cũng ra, ví dụ \"bao gia\") hoặc lọc theo nhóm. Mỗi thẻ có nghĩa đầy đủ, tên tiếng Anh, ý nghĩa; bấm **Cách dùng trong hệ thống** để xem các bước và **Mở …** để vào thẳng chức năng.",
                    "Tab **Quy trình**: 5 quy trình thường gặp (mua thông thường, đấu thầu, thực hiện hợp đồng, đưa NCC mới vào làm việc, thanh toán). Mỗi bước có mã màu xanh – bấm vào để nhảy tới giải thích của thuật ngữ đó.",
                    "Có thể gửi đường dẫn trực tiếp tới một thuật ngữ, ví dụ **/Glossary#grn**.",
                    "**Quản trị** chỉnh nội dung ngay trên giao diện: bấm **Chỉnh nội dung trang này** (hoặc **Thiết lập → Tổng quan thiết lập → Từ viết tắt & quy trình**). Hai tab **Thuật ngữ** và **Quy trình** liệt kê mục có sẵn (**Có sẵn**), mục đã sửa (**Đã sửa**), mục công ty tự thêm (**Tự thêm**) và mục đang ẩn.",
                    "**+ Thêm thuật ngữ**: nhập từ viết tắt, nghĩa đầy đủ, tên tiếng Anh, nhóm (chọn nhóm có sẵn hoặc gõ nhóm mới), ý nghĩa, các bước (mỗi dòng một bước, dùng **chữ** để in đậm) và liên kết tới chức năng (đường dẫn nội bộ bắt đầu bằng /, ví dụ /PurchaseOrders). **Sửa** áp dụng cho cả mục có sẵn; **Ẩn** / **Hiện lại**; **Khôi phục** đưa mục có sẵn về bản gốc; **Xóa** chỉ cho mục tự thêm.",
                    "**+ Thêm quy trình**: mỗi dòng một bước theo dạng «Nội dung | MÃ» – ví dụ **Nhận hàng, lập phiếu | GRN** – mã là tùy chọn và hiện thành nút bấm xem giải thích; mã phải có trong danh sách thuật ngữ. **Khôi phục toàn bộ** xóa mọi chỉnh sửa và quay về nội dung có sẵn.",
                    "Mọi thay đổi của quản trị được ghi vào **Lịch sử thay đổi** (nút ở đầu trang thiết lập, hoặc nút **Lịch sử** ở từng dòng): thời gian, người sửa, loại (Thêm / Sửa / Ẩn / Hiện lại / Khôi phục / Xóa), tóm tắt các trường đã đổi và bảng **Trước – Sau** khi bấm **Xem chi tiết**. Lọc theo loại, mã hoặc tìm theo người / nội dung.",
                    "Bấm **Khôi phục về trước** ở một dòng để đưa thuật ngữ / quy trình đó về trạng thái ngay trước thay đổi (kể cả hoàn tác một lần xóa). Việc khôi phục cũng được ghi vào lịch sử; nhãn **Đã đổi sau đó** cho biết nội dung hiện tại đã khác kết quả của dòng đó.",
                },
                new[]
                {
                    "Lịch sử giữ vô thời hạn (xem 200 dòng mới nhất); chỉ ghi thay đổi từ khi có tính năng này. Có sẵn 58 thuật ngữ và 5 quy trình. Chỉnh sửa lưu chung cho toàn tập đoàn (không theo từng pháp nhân) và có hiệu lực ngay cho mọi người dùng; chỉ Quản trị chỉnh được. Mô tả luật, thuế chỉ ở mức hướng dẫn sử dụng, không thay văn bản pháp luật.",
                    "Liên kết ngoài hệ thống (http://, //, javascript:) bị từ chối; nội dung nhập được mã hóa nên không chèn được HTML. Phần giải thích do công ty tự thêm không có bản dịch tiếng Anh.",
                    "Tiếng Anh: tên thuật ngữ tiếng Anh luôn hiển thị; phần giải thích chi tiết hiện bằng tiếng Việt.",
                },
                new[] { new GuideShot("glossary-terms", "Danh sách từ viết tắt, tìm kiếm và lọc theo nhóm"), new GuideShot("glossary-procs", "Quy trình nối các thuật ngữ thành chuỗi bước"), new GuideShot("glossary-manage", "Quản trị: thiết lập thuật ngữ và quy trình"), new GuideShot("glossary-edit", "Form sửa một thuật ngữ"), new GuideShot("glossary-history", "Lịch sử thay đổi kèm bảng Trước – Sau") }, "/Glossary", "Mở từ viết tắt & quy trình"),
            new GuideSection("quality-gates", "Kiểm thử trình duyệt và đo hiệu năng", "Quản trị, người triển khai",
                "Hai bộ công cụ chạy trước khi nâng cấp hoặc đưa lên môi trường thật để biết các luồng chính vẫn đúng và trang không chậm khi dữ liệu lớn.",
                new[]
                {
                    "**Kiểm thử trình duyệt**: chạy **bash tests/e2e/run.sh** (cần Docker, hệ thống đang chạy cổng 8110 và có dữ liệu mẫu). Bộ kiểm thử mở trình duyệt thật theo từng vai trò: đăng nhập và phân quyền, quét 28 trang chính tìm lỗi 5xx / lỗi JavaScript, người đề nghị tạo PR rồi cấp trên duyệt, nhập Excel (kiểm tra, bỏ qua lỗi, trùng), khóa tài khoản ngắt phiên, cổng nhà cung cấp. Chạy xong tự dọn dữ liệu thử.",
                    "**Đo hiệu năng**: **scripts/perf-seed.sql** nhân bản chứng từ thành hàng chục nghìn dòng (số PERF-xxxxxx), đo thời gian mở các trang danh sách, rồi **scripts/perf-clean.sql** dọn. Đã đo với 30.000 PO, PR, hóa đơn và 230.000 dòng nhật ký.",
                    "Sau đợt đo đã sửa: danh sách PO phân trang phía máy chủ (trước đây trả 14 MB), hộp duyệt giới hạn 200 mục mỗi nhóm, danh sách hóa đơn không kéo kèm file đính kèm và tính hóa đơn còn thiếu ngay trong cơ sở dữ liệu.",
                },
                new[]
                {
                    "Kết quả đo ở 30.000 chứng từ mỗi loại: PO 0,07 giây (trước 1,4 giây); hóa đơn 2 giây (trước 12 giây); hộp duyệt 5 giây (trước 27 giây); gói mua sắm 2,7 giây và trang chủ 1,6 giây chưa tối ưu thêm. Các danh sách khác chưa đo ở quy mô này và đa số chưa phân trang phía máy chủ.",
                    "Kiểm thử trình duyệt chạy trên dữ liệu mẫu và một trình duyệt (Chromium); chưa có chạy tự động trên máy chủ CI và chưa kiểm thử các trình duyệt khác hay thiết bị di động.",
                },
                Array.Empty<GuideShot>(), null, null),
        });
}
