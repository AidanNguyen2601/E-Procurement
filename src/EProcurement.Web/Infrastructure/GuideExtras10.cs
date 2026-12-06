namespace EProcurement.Web.Infrastructure;

/// <summary>Chương hướng dẫn vận hành thực tế: nhập dữ liệu nền từ Excel, bàn giao khi nhân sự thay đổi, mật khẩu và phiên đăng nhập, xuất bút toán kế toán, công nợ cho nhà cung cấp, kiểm thử và đo hiệu năng</summary>
public static partial class GuideContent
{
    private static GuideChapter GoLive() => new("go-live", "Đưa vào vận hành", "database",
        "Nhập dữ liệu nền từ Excel, bàn giao công việc khi nhân sự thay đổi, chính sách mật khẩu, xuất bút toán sang kế toán, công nợ cho nhà cung cấp, kiểm thử và đo hiệu năng.",
        new[]
        {
            new GuideSection("data-import", "Nhập dữ liệu nền từ Excel", "Mua hàng (NCC, hàng hóa, tồn kho); Quản trị / Giám đốc (ngân sách, hợp đồng, đơn hàng)",
                "Đưa nhà cung cấp, hàng hóa, tồn kho đầu kỳ, ngân sách năm, hợp đồng (kèm mốc thanh toán, bảo lãnh, điều khoản phạt, điều chỉnh giá) và đơn hàng đang mở từ file Excel vào hệ thống, có kiểm tra từng dòng trước khi ghi.",
                new[]
                {
                    "Mở **Danh mục → Nhập dữ liệu từ Excel**. Mỗi loại dữ liệu có thẻ riêng; bấm **Tải file mẫu (.xlsx)** để lấy file đúng cột, dòng ví dụ và ghi chú cột bắt buộc.",
                    "Điền dữ liệu vào file mẫu (xóa dòng ví dụ). Tên cột có thể viết không dấu hoặc tên gần giống (ví dụ MST, DVT) – hệ thống nhận diện dòng tiêu đề kể cả khi phía trên có dòng tiêu đề tự do.",
                    "Chọn file rồi bấm **Kiểm tra (chưa ghi)**: bảng kết quả liệt kê từng dòng là **Hợp lệ**, **Đã có** (trùng dữ liệu sẵn có – bỏ qua) hoặc **Lỗi** kèm lý do cụ thể. Dòng lỗi xếp lên đầu.",
                    "Sửa file theo các lỗi, kiểm tra lại cho tới khi sạch, rồi bấm **Nhập**. Mặc định nếu còn dòng lỗi thì **không ghi dòng nào**; chọn **Bỏ qua dòng lỗi** nếu muốn nhập các dòng đạt và xử lý dòng lỗi sau.",
                    "Nhà cung cấp nhập vào ở trạng thái **Chờ thẩm định**; Quản trị / Giám đốc có thể chọn **Đặt «Đã phê duyệt»** cho nhà cung cấp đang giao dịch. Nhóm hàng ghi theo mã hoặc tên, nhiều nhóm cách nhau dấu chấm phẩy.",
                    "**Hợp đồng đang thực hiện**: số hợp đồng, tên, mã số thuế NCC (NCC phải có sẵn – nhập NCC trước), giá trị, VAT, ngày ký, hiệu lực từ / đến, điều khoản thanh toán, hợp đồng khung, trạng thái (Đang hiệu lực / Đã hoàn thành). Ngày nhận dd/MM/yyyy, yyyy-MM-dd và cả ô ngày của Excel. Cột tùy chọn: **Giữ lại mỗi đợt / tối đa (%)**, **Bảo đảm thực hiện**, **Số bảo lãnh**, **Bảo lãnh hiệu lực đến**, **Hết hạn bảo hành**, **Phạt chậm giao (%/ngày)** và **Mức phạt tối đa (%)** (mặc định 0,1 và 8), **Bắt đầu / Thu hồi hết tạm ứng (% lũy kế)** (mặc định 0 và 100).",
                    "**Đơn hàng đang mở**: mỗi dòng Excel là một dòng hàng; PO nhiều dòng thì lặp số PO, mã số thuế NCC, ngày đặt, ngày giao, VAT ở từng dòng và phải giống nhau. Có cột «Số lượng đã nhận»: PO được ghi ở trạng thái Đã phát hành, Nhận một phần hoặc Đã nhận đủ, để hóa đơn đối chiếu được với số đã nhận. **Một PO có dòng lỗi thì cả PO không được nhập.**",
                    "**Mốc thanh toán hợp đồng** (nhập sau khi đã có hợp đồng): số hợp đồng, tên đợt, loại (Đợt thanh toán / Tạm ứng), tỷ lệ (% giá trị hợp đồng), ngày dự kiến, điều kiện. Số tiền tự tính = tỷ lệ × giá trị hợp đồng gồm VAT như khi thêm tay; tổng tỷ lệ các đợt của một hợp đồng (kể cả đợt đã có) không quá 100% – dòng làm vượt bị báo lỗi; đợt trùng tên được bỏ qua. Chỉ gắn vào hợp đồng đang hiệu lực.",
                    "**Bảo lãnh hợp đồng**: số hợp đồng, loại (**Bảo lãnh tạm ứng** / bảo hành / thực hiện), giá trị, số bảo lãnh, ngân hàng phát hành, hiệu lực đến, ngày giải tỏa (nếu có). Bảo lãnh tạm ứng còn hiệu lực và đủ giá trị là điều kiện để đề nghị thanh toán tạm ứng của hợp đồng. Bảo lãnh trùng (cùng loại và số bảo lãnh, hoặc cùng giá trị và ngày hết hạn nếu không có số) được bỏ qua.",
                    "**Điều khoản hợp đồng (gồm điều khoản phạt)**: số hợp đồng, tiêu đề, nội dung tối đa 4.000 ký tự – dùng cho phạt chi tiết ngoài mức phạt chậm giao: phạt chất lượng, phạt vi phạm, thời hạn khắc phục, điều kiện áp dụng. Điều khoản hiện ở màn **Quản lý hợp đồng**, cùng danh sách điều khoản chuẩn; điều khoản trùng tiêu đề được bỏ qua. Mức phạt chậm giao tính tự động nằm ở hai cột của hợp đồng nêu trên.",
                    "**Công thức điều chỉnh giá** (hợp đồng đơn giá điều chỉnh, Pn = P0 × (a + Σ bi × Ii/I0i)): mỗi dòng một thành phần (vật liệu, nhân công, máy…) với **tỷ trọng** (0–1, ví dụ 0,4 = 40%) và **chỉ số gốc**. Tổng tỷ trọng các thành phần của một hợp đồng không quá 1; phần còn lại là phần cố định a.",
                    "**Kỳ điều chỉnh giá** (nhập sau khi đã có công thức): số hợp đồng, kỳ, giá trị kỳ (trước VAT), **chỉ số kỳ** dạng `Vật liệu=112; Nhân công=105` (đủ mọi thành phần), trạng thái. Hệ thống tự tính hệ số và tiền điều chỉnh như khi lập tay (ví dụ a = 0,3, vật liệu 0,4 × 112/100, nhân công 0,3 × 105/100 → hệ số 1,063; giá trị kỳ 200 triệu → 12,6 triệu). Mặc định kỳ vào ở **Chờ duyệt** để Giám đốc duyệt như bình thường; chỉ chọn **Đã duyệt** cho kỳ chưa thanh toán ở hệ thống cũ vì phần tăng sẽ được phép đề nghị thanh toán. Không nhập kỳ đã thanh toán xong (sẽ bị thanh toán lần nữa) hay hợp đồng đã quyết toán.",
                    "**Nghĩa vụ hợp đồng**: số hợp đồng, nghĩa vụ, bên thực hiện (Nhà cung cấp / Bên mua), hạn, lặp lại (tháng), người phụ trách (tên đăng nhập), trạng thái (Đang chờ / Đã hoàn thành / Miễn – hủy; miễn – hủy phải có ghi chú lý do), ngày hoàn thành. Nghĩa vụ đang chờ vào danh sách nhắc việc như bình thường; trùng khi cùng hợp đồng, tên và hạn.",
                    "**Chỉ tiêu KPI / SLA** (mục tiêu, đơn vị, càng cao càng tốt, % phạt mỗi kỳ không đạt) rồi **Kết quả đo KPI** (chỉ tiêu, kỳ đo, kết quả; mỗi kỳ một kết quả cho mỗi chỉ tiêu). Kết quả đo chỉ dùng để **gợi ý** mức phạt khi quyết toán, hệ thống không tự trừ tiền.",
                    "**Biên bản nghiệm thu dịch vụ** (nhiều dòng, lặp số biên bản và thông tin chung ở từng dòng): hợp đồng, kỳ từ – đến, tiêu đề, đợt thanh toán (tên đợt đã nhập ở mốc thanh toán), trạng thái (**Đã xác nhận** mặc định / Nháp), từng hạng mục với số lượng, đơn giá và «Đạt yêu cầu». Giá trị nghiệm thu chỉ tính dòng đạt; biên bản đã xác nhận là căn cứ để đề nghị thanh toán đợt (khi bật yêu cầu nghiệm thu) nên **chỉ Quản trị / Giám đốc** nhập; một dòng lỗi thì cả biên bản không được nhập.",
                    "**Hợp đồng cũ đã đóng**: cột Trạng thái của hợp đồng nhận thêm **Chấm dứt** và **Đã thanh lý** để đưa hợp đồng đã kết thúc ở hệ thống cũ vào làm lịch sử (hợp đồng đã đóng không nhận thêm mốc thanh toán, bảo lãnh, nghĩa vụ, nghiệm thu…).",
                    "**Tồn kho đầu kỳ**: mã hàng, tồn đầu kỳ, ngày bắt đầu theo dõi, điểm đặt hàng lại, tồn an toàn, số lượng đặt mỗi lần, thời gian giao hàng; mặt hàng đã được theo dõi tồn kho thì bỏ qua.",
                    "Hợp đồng, đơn hàng, kỳ điều chỉnh giá và biên bản nghiệm thu đã xác nhận đi thẳng vào trạng thái đang thực hiện (không qua quy trình duyệt) và ghi chú «Nhập từ hệ thống cũ» nên **chỉ Quản trị / Giám đốc** nhập được; ngân sách cũng vậy. Bảo lãnh, điều khoản, công thức, mốc thanh toán, nghĩa vụ, KPI và tồn kho do bộ phận Mua hàng nhập.",
                },
                new[]
                {
                    "Tối đa 5.000 dòng và 8 MB mỗi lần; chỉ nhận .xlsx. Mã số thuế bị Excel bỏ số 0 đầu (9 số) được tự bù và có cảnh báo. Số nhận cả kiểu Việt (1.250.000) lẫn Anh (1,250,000).",
                    "Chỉ **thêm mới**: dòng trùng (mã số thuế của NCC, mã hàng, năm + phòng ban + nhóm của ngân sách) bị bỏ qua, không ghi đè. Sửa dữ liệu đã có tại màn hình tương ứng.",
                    "Phòng ban của ngân sách phải đúng tên trong Danh mục dùng chung; nhập ngân sách chỉ dành cho Quản trị và Giám đốc. Mọi bản ghi mới nằm trong Nhật ký thay đổi dữ liệu như thao tác thường.",
                    "Chưa nhập hàng loạt: **biên bản quyết toán** (hệ thống tính từ thanh toán thực tế, nhập tay dễ lệch sổ – hợp đồng cũ đã đóng nhập bằng trạng thái «Đã thanh lý»), phiếu nhận hàng riêng (số đã nhận ghi thẳng trên dòng PO) và thanh toán. Mọi loại nhập chỉ **thêm mới** – sửa hoặc xóa dòng đã nhập bằng màn hình tương ứng (ví dụ công thức điều chỉnh giá trên màn hình hợp đồng). Đơn hàng nhập không kèm phiếu nhận hàng: số «đã nhận» ghi thẳng trên dòng PO. Chưa có nhập hàng loạt cho phiếu nhận hàng, hóa đơn hay thanh toán.",
                },
                new[] { new GuideShot("import-index", "Các loại dữ liệu nhập được (15 loại), tải file mẫu cho từng loại"), new GuideShot("import-result", "Kết quả kiểm tra từng dòng trước khi ghi"), new GuideShot("import-price-adjustment", "Kỳ điều chỉnh giá: hệ số và tiền điều chỉnh tự tính; thiếu chỉ số thành phần thì báo lỗi") }, "/DataImport", "Mở nhập dữ liệu"),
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
                    "**Buộc đổi mật khẩu**: khi quản trị đặt hoặc đặt lại mật khẩu cho một người (tạo mới, hoặc nhập mật khẩu ở form sửa), người đó bị chuyển thẳng tới trang **Đổi mật khẩu** ở lần truy cập tới và không vào được trang nào khác cho tới khi đổi. Có thể tick riêng **Bắt đổi mật khẩu ở lần đăng nhập tới** ở form người dùng. Quản trị đổi mật khẩu của chính mình thì không bị buộc.",
                    "**Hết hạn mật khẩu**: ở **Thiết lập → Bảo mật đăng nhập** đặt số ngày hết hạn (0 = không hết hạn, tối đa 730). Hạn tính từ lần đổi gần nhất (hoặc ngày tạo tài khoản nếu chưa ghi nhận); quá hạn thì người dùng bị buộc đổi. Trang hiển thị số người đã quá hạn theo mức đang nhập trước khi lưu.",
                    "**Nhà cung cấp quên mật khẩu**: người mua hàng mở chi tiết nhà cung cấp → bảng **Tài khoản cổng** → **Đặt lại mật khẩu**. Hệ thống tạo mật khẩu tạm 12 ký tự đạt chính sách, hiện **một lần** trên màn hình (chuyển cho nhà cung cấp qua kênh an toàn, không gửi tự động); mật khẩu cũ mất hiệu lực, tài khoản được mở khóa và nhà cung cấp bị buộc đổi ngay ở lần đăng nhập đầu – chỉ vào được trang Hồ sơ để đổi mật khẩu.",
                    "Nút **Bắt mọi người dùng khác đổi mật khẩu ngay** buộc toàn bộ tài khoản đang hoạt động (trừ tài khoản của bạn) đổi ở lần truy cập tới – dùng khi nghi ngờ lộ mật khẩu. Tùy chọn **Bắt đổi ngay khi quản trị đặt / đặt lại** tắt được nếu không muốn.",
                },
                new[]
                {
                    "Chính sách chỉ áp khi **đặt hoặc đổi** mật khẩu, không áp khi đăng nhập; tài khoản mẫu (Abc@123) vẫn vào được và nên đổi trước khi dùng thật.",
                    "Phiên đăng nhập hết hạn sau 8 giờ không hoạt động. Không có kiểm tra mật khẩu đã lộ trên internet. Chính sách hết hạn mật khẩu áp dụng cho cả tài khoản nhà cung cấp trên cổng.",
                },
                new[] { new GuideShot("password-hint", "Gợi ý chính sách mật khẩu khi đổi"), new GuideShot("security-policy", "Quản trị: hết hạn mật khẩu và buộc đổi mật khẩu"), new GuideShot("vendor-reset-password", "Mua hàng đặt lại mật khẩu cổng nhà cung cấp: mật khẩu tạm chỉ hiện một lần") }, "/Account/ChangePassword", "Đổi mật khẩu"),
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
                    "**Kiểm thử trình duyệt**: chạy **bash tests/e2e/run.sh** (cần Docker, hệ thống đang chạy cổng 8110 và có dữ liệu mẫu). Sáu bộ kiểm thử (khoảng 120 kiểm tra) mở trình duyệt thật theo từng vai trò: đăng nhập và phân quyền, quét 29 trang chính tìm lỗi 5xx / lỗi JavaScript, người đề nghị tạo PR rồi cấp trên duyệt, nhập Excel (NCC, hàng hóa, hợp đồng và toàn bộ chuỗi mốc / bảo lãnh / điều khoản / điều chỉnh giá / nghĩa vụ / KPI / nghiệm thu, đơn hàng, tồn kho), khóa tài khoản ngắt phiên, mật khẩu hết hạn / buộc đổi, đặt lại mật khẩu cổng nhà cung cấp, xuất toàn bộ kết quả lọc, trang Từ viết tắt và lịch sử. Dọn dữ liệu thử trước và sau khi chạy; mã thoát khác 0 nếu có kiểm tra thất bại. Cũng chạy được trong CI (job e2e).",
                    "**Đo hiệu năng**: **scripts/perf-seed.sql** nhân bản chứng từ thành hàng chục nghìn dòng (số PERF-xxxxxx), đo thời gian mở các trang danh sách, rồi **scripts/perf-clean.sql** dọn. Đã đo với 30.000 PO, PR, hóa đơn và 230.000 dòng nhật ký.",
                    "Sau các đợt đo đã sửa: **hầu hết danh sách** (PO, PR, hợp đồng, NCC, hàng hóa, gói mua sắm, gói thầu, RFQ, hóa đơn, thanh toán, nhận hàng, ghi có, nghiệm thu, khiếu nại… – 20 màn hình) phân trang phía máy chủ với thanh chọn số dòng / trang, giữ nguyên bộ lọc (trước đây một số bị cắt cứng ở 200–1.000 dòng nên không xem được dòng cũ); Dashboard cộng dồn chi tiêu ngay trong cơ sở dữ liệu thay vì nạp mọi PO; hộp duyệt giới hạn 200 mục mỗi nhóm, kiểm tra ngân sách cho 60 đề nghị đầu; danh sách hóa đơn không kéo kèm file đính kèm; thêm chỉ mục theo trạng thái cho PR, PO, hóa đơn, RFQ, gói thầu, chỉ định thầu.",
                    "**Xuất Excel khi danh sách nhiều trang**: nút Xuất Excel của bảng chỉ xuất dòng đang hiển thị; dùng nút **Xuất toàn bộ kết quả lọc (N)** cạnh thanh phân trang để xuất mọi dòng khớp bộ lọc (tối đa 5.000 dòng mỗi lần – thu hẹp bộ lọc nếu nhiều hơn). Trang tự tải file rồi quay lại đúng trang và cỡ trang đang xem.",
                },
                new[]
                {
                    "Kết quả đo ở 30.000 PO / PR / hóa đơn (chứng từ độc lập): Lưu trữ hồ sơ 0,10 giây (trước 3,0 giây, tính theo lô thay vì từng gói); báo cáo giao hàng 194 KB (trước 4,2 MB, bảng PO trễ hạn chỉ liệt kê 300 PO trễ nhiều nhất); hóa đơn 0,09 giây (ban đầu 12 giây); PO 0,09 giây (ban đầu 1,4 giây và 14 MB); Dashboard 0,15 giây (ban đầu 1,4–2,3 giây); hộp duyệt 1,2 giây (ban đầu 27 giây); mọi danh sách còn lại 20–110 ms. Số liệu đo trên máy phát triển với dữ liệu nhân bản, chỉ mang tính tham khảo; các báo cáo tiêu chuẩn đo được 0,03–0,5 giây (báo cáo đấu thầu 1,4 giây vì tính từng gói); báo cáo động chưa đo.",
                    "Kiểm thử trình duyệt chạy trên dữ liệu mẫu và một trình duyệt (Chromium); chưa có chạy tự động trên máy chủ CI và chưa kiểm thử các trình duyệt khác hay thiết bị di động.",
                },
                new[] { new GuideShot("export-all", "Danh sách nhiều trang: chọn số dòng / trang và nút Xuất toàn bộ kết quả lọc") }, "/Vendors", "Mở danh sách nhà cung cấp"),
        });
}
