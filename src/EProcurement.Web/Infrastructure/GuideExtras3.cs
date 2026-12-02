namespace EProcurement.Web.Infrastructure;

/// <summary>Chương hướng dẫn mô hình holding nhiều pháp nhân</summary>
public static partial class GuideContent
{
    private static GuideChapter Holding() => new("holding", "Holding – nhiều pháp nhân", "building",
        "Một hệ thống phục vụ nhiều pháp nhân của tập đoàn: chứng từ tách theo pháp nhân, người dùng chỉ thấy pháp nhân được gán, ban điều hành tập đoàn xem hợp nhất, cấu hình có mặc định chung và ghi đè riêng.", new[]
        {
            new GuideSection("h-concept", "Nguyên tắc: cái gì tách, cái gì dùng chung", "Mọi người dùng nội bộ", "Hiểu phạm vi dữ liệu trước khi làm việc.",
                new[] { "Mỗi **chứng từ** thuộc đúng **một pháp nhân** (pháp nhân đang làm việc lúc tạo). Người dùng chỉ thấy và thao tác chứng từ của pháp nhân đang chọn; mở trực tiếp chứng từ pháp nhân khác bằng đường dẫn sẽ báo **không tìm thấy**.", "**Nhà cung cấp, hàng hóa và nhóm hàng, danh mục dùng chung, thư viện pháp lý, điều khoản chuẩn, tỷ giá, ngân hàng giá, tài khoản người dùng** dùng chung toàn tập đoàn – một nhà cung cấp, nhiều pháp nhân cùng mua.", "**Người dùng cấp tập đoàn** (Ban điều hành, Quản trị) có thể xem hợp nhất mọi pháp nhân và chuyển sang bất kỳ pháp nhân nào; người dùng khác chỉ làm việc trong các pháp nhân được gán.", "**Cấu hình** (hạn mức phê duyệt, mốc thời gian theo luật, cảnh báo, biểu mẫu in, email…) có **mặc định tập đoàn** và có thể **ghi đè riêng cho từng pháp nhân**.", "Pháp nhân gốc (mã **HQ**) là pháp nhân tạo sẵn khi nâng cấp: toàn bộ chứng từ trước đây thuộc pháp nhân này, số chứng từ giữ nguyên." },
                new[] { "Giai đoạn này **chưa có** nghiệp vụ mua bán nội bộ giữa các pháp nhân và gom một gói cho nhiều pháp nhân: mỗi gói, hợp đồng, đơn hàng thuộc một pháp nhân. Mua từ pháp nhân khác trong tập đoàn tạm lập như mua từ một nhà cung cấp thông thường (đăng ký pháp nhân bán là nhà cung cấp)." },
                Array.Empty<GuideShot>()) with
            {
                Fields = new[]
                {
                    "Đề nghị mua hàng, kế hoạch mua sắm năm, ngân sách|Theo pháp nhân|Ngân sách và kế hoạch năm tính riêng từng pháp nhân",
                    "Gói mua sắm, KHLCNT, tiến độ gói|Theo pháp nhân|Quyền theo gói cũng theo pháp nhân",
                    "Chào hàng cạnh tranh, chỉ định, đấu thầu, sơ tuyển, RFI / RFP, đấu giá ngược|Theo pháp nhân|Nhà cung cấp được mời là dùng chung",
                    "Hợp đồng, nghiệm thu, quyết toán, đơn mua hàng, phiếu nhận hàng, hóa đơn, thanh toán|Theo pháp nhân|Đối chiếu ba bên trong cùng một pháp nhân",
                    "Cơ cấu tổ chức (phòng ban)|Theo pháp nhân|Tên phòng ban không trùng trong cùng pháp nhân, có thể trùng giữa các pháp nhân",
                    "Tồn kho, chính sách tồn, tiết kiệm|Theo pháp nhân|Tồn kho tính riêng từng pháp nhân",
                    "Hạn mức phê duyệt|Mặc định tập đoàn + ghi đè pháp nhân|Thứ tự: pháp nhân + phòng ban → pháp nhân → tập đoàn + phòng ban → tập đoàn → cấu hình hệ thống",
                    "Cảnh báo, mốc thời gian theo luật, hạn mức & thời gian gói, biểu mẫu in, email và mẫu thông báo, tiêu chí đánh giá NCC|Mặc định tập đoàn + ghi đè pháp nhân|Lưu khi đang đứng trong một pháp nhân thì chỉ áp dụng cho pháp nhân đó",
                    "Mã tự sinh số chứng từ|Dùng chung|Pháp nhân khác gốc thêm mã pháp nhân đứng đầu số (ví dụ ABC-PR-2026-0001)",
                    "Nhà cung cấp, hồ sơ pháp lý, rủi ro nhà cung cấp, hàng hóa, nhóm hàng, danh mục dùng chung, thư viện pháp lý, điều khoản chuẩn, tỷ giá, ngân hàng giá, tiêu chí|Dùng chung toàn tập đoàn|—",
                    "Tài khoản người dùng|Dùng chung|Gán một hoặc nhiều pháp nhân, một pháp nhân mặc định",
                },
            },
            new GuideSection("h-switch", "Chuyển pháp nhân đang làm việc và xem hợp nhất", "Người dùng thuộc nhiều pháp nhân; người dùng cấp tập đoàn", "Làm việc trong đúng pháp nhân.",
                new[] { "Trên thanh trên cùng, bấm nút **pháp nhân** (hiện mã pháp nhân đang làm việc hoặc **Tất cả pháp nhân**).", "Chọn **một pháp nhân**: mọi danh sách, báo cáo, số liệu Dashboard chỉ gồm chứng từ pháp nhân đó; chứng từ tạo mới thuộc pháp nhân đó.", "Người dùng cấp tập đoàn chọn thêm **Tất cả pháp nhân (xem hợp nhất)**: thấy mọi pháp nhân, số liệu cộng gộp; trang hiện dải thông báo màu xanh nhắc đang ở chế độ hợp nhất.", "Lựa chọn được nhớ theo trình duyệt; mỗi lần mở trang hệ thống kiểm tra lại quyền của bạn với pháp nhân đó." },
                new[] { "Ở chế độ hợp nhất, chứng từ tạo mới thuộc **pháp nhân mặc định** của bạn – muốn tạo ở pháp nhân khác hãy chuyển sang pháp nhân đó trước.", "Người dùng chỉ thuộc một pháp nhân không thấy nút chuyển pháp nhân." },
                new[] { Pm("entity-switch", "Dashboard của người dùng cấp tập đoàn ở chế độ hợp nhất", "Nút chọn pháp nhân đang làm việc (mã pháp nhân hoặc Tất cả pháp nhân)", "Nút tạo nhanh Đề nghị mua hàng – tạo cho pháp nhân đang làm việc", "Dải thông báo đang xem hợp nhất"), P("pr-abc", "Người dùng chỉ thuộc pháp nhân ABC: danh sách chỉ có chứng từ ABC (số mang mã ABC-)") }) with
            {
                Example = new[] { "Đăng nhập **director** (cấp tập đoàn): Dashboard hiện số liệu cộng gộp của mọi pháp nhân.", "Bấm nút pháp nhân → chọn **ABC – Công ty TNHH Thương mại ABC**: Dashboard và danh sách chỉ còn chứng từ ABC.", "Mở **Yêu cầu mua sắm**: chỉ thấy PR bắt đầu bằng ABC-.", "Quay lại **Tất cả pháp nhân** để xem hợp nhất." },
                Trouble = new[] { "Không thấy chứng từ cần tìm|Có thể bạn đang ở pháp nhân khác: kiểm tra mã pháp nhân ở nút trên cùng và chuyển đúng pháp nhân.", "Mở đường dẫn chứng từ báo không tìm thấy|Chứng từ thuộc pháp nhân bạn không được gán hoặc đang không chọn; nhờ Quản trị gán thêm pháp nhân.", "Không có nút chuyển pháp nhân|Tài khoản chỉ thuộc một pháp nhân và không phải cấp tập đoàn." },
            },
            new GuideSection("h-admin", "Quản lý pháp nhân", "Quản trị hệ thống", "Khai báo và duy trì danh sách pháp nhân của tập đoàn.",
                new[] { "Vào **Thiết lập → Pháp nhân của tập đoàn** (hoặc nút pháp nhân → Quản lý pháp nhân).", "Bấm **+ Thêm pháp nhân**: nhập **Mã** (2–10 chữ / số), **Tên**, mã số thuế, địa chỉ, điện thoại, người đại diện; chọn có **thêm mã pháp nhân vào số chứng từ** hay không; **Lưu**.", "Bấm **Sửa** để đổi thông tin hoặc ngừng hoạt động pháp nhân (không ngừng được pháp nhân gốc).", "Bấm **Xóa cấu hình riêng** trên dòng pháp nhân (khi cột Cấu hình riêng lớn hơn 0) để bỏ mọi ghi đè và quay về mặc định tập đoàn.", "**Nạp dữ liệu mẫu holding** tạo thêm hai pháp nhân mẫu ABC, XYZ cùng phòng ban, ngân sách, đề nghị, đơn hàng và người dùng riêng để học thử." },
                new[] { "Pháp nhân đã phát sinh chứng từ chỉ được **ngừng hoạt động**, không xóa.", "Sau khi thêm pháp nhân mới, nhớ **gán người dùng** và **tạo cơ cấu phòng ban** cho pháp nhân đó." },
                new[] { Pm("legal-entities", "Danh sách pháp nhân (tài khoản Quản trị)", "Nạp dữ liệu mẫu holding", "Báo cáo hợp nhất theo pháp nhân", "Thêm pháp nhân mới", "Sửa thông tin / ngừng hoạt động") }) with
            {
                Fields = new[]
                {
                    "Mã pháp nhân|Mã viết tắt (HQ, ABC, XYZ…)|2–10 chữ hoặc số, không trùng; tự viết hoa",
                    "Tên pháp nhân, Mã số thuế, Địa chỉ, Điện thoại, Người đại diện|Thông tin pháp lý|In trên biểu mẫu nếu đặt ở Thiết lập → Biểu mẫu",
                    "Đang hoạt động|Còn nhận chứng từ mới và cho chọn ở nút chuyển pháp nhân|Pháp nhân gốc luôn hoạt động",
                    "Là pháp nhân mẹ (holding)|Đánh dấu công ty mẹ|Chỉ để nhận diện",
                    "Thêm mã pháp nhân vào số chứng từ|Số chứng từ mới có mã đứng đầu (ABC-PR-2026-0001)|Pháp nhân gốc giữ số cũ; số đếm riêng từng pháp nhân",
                    "Người dùng / PR + PO / Cấu hình riêng|Số người dùng, số chứng từ, số cấu hình ghi đè của pháp nhân|Chỉ để tham khảo",
                },
            },
            new GuideSection("h-users", "Gán người dùng vào pháp nhân", "Quản trị hệ thống", "Quyết định ai làm việc ở pháp nhân nào.",
                new[] { "Vào **Phân quyền người dùng** → **Sửa** (hoặc **Thêm**) người dùng.", "Ở **Pháp nhân được làm việc** tích một hoặc nhiều pháp nhân.", "Chọn **Pháp nhân mặc định**: pháp nhân mở ra khi đăng nhập và nơi chứng từ mới được tạo khi xem hợp nhất.", "Tích **Cấp tập đoàn** cho người cần xem hợp nhất mọi pháp nhân (Ban điều hành, Quản trị).", "**Lưu**." },
                new[] { "Phải chọn ít nhất một pháp nhân, trừ khi tích Cấp tập đoàn.", "Người đề nghị của pháp nhân ABC chỉ thấy phòng ban, ngân sách, chứng từ của ABC; người duyệt làm việc ở nhiều pháp nhân duyệt từng pháp nhân khi chuyển sang pháp nhân đó." },
                new[] { Pm("user-entities", "Biểu mẫu người dùng: gán pháp nhân", "Danh sách pháp nhân được làm việc", "Pháp nhân mặc định", "Tích Cấp tập đoàn để xem hợp nhất") }) with
            {
                Fields = new[] { "Pháp nhân được làm việc|Các pháp nhân người dùng được chọn ở nút chuyển pháp nhân|Ít nhất một", "Pháp nhân mặc định|Pháp nhân mở khi đăng nhập; nơi tạo chứng từ ở chế độ hợp nhất|Nằm trong danh sách trên", "Cấp tập đoàn|Thấy và báo cáo hợp nhất mọi pháp nhân, chuyển sang bất kỳ pháp nhân nào|Chỉ cấp cho người cần" },
                Trouble = new[] { "Người dùng đăng nhập không thấy dữ liệu|Chưa được gán pháp nhân có dữ liệu; gán đúng pháp nhân.", "Phòng ban của người dùng không có trong danh mục|Phòng ban lấy theo cơ cấu của pháp nhân đang chọn; tạo phòng ban đó ở Cơ cấu tổ chức của pháp nhân." },
            },
            new GuideSection("h-config", "Cấu hình mặc định tập đoàn và ghi đè theo pháp nhân", "Quản trị hệ thống", "Đặt một bộ quy tắc chung rồi điều chỉnh riêng khi một pháp nhân khác biệt.",
                new[] { "Chuyển sang **Tất cả pháp nhân** (người dùng cấp tập đoàn) rồi vào trang cấu hình (ví dụ Thiết lập → Mốc thời gian theo luật, Cảnh báo, Biểu mẫu, Email, **Ma trận phê duyệt**) → **Lưu**: đây là **mặc định tập đoàn**, mọi pháp nhân kế thừa.", "Muốn pháp nhân ABC khác: chuyển sang **ABC**, mở đúng trang cấu hình đó, chỉnh và **Lưu**: chỉ áp dụng cho ABC (tạo **ghi đè**); pháp nhân khác vẫn theo mặc định.", "Hạn mức phê duyệt: đang ở một pháp nhân, đặt hạn mức riêng cho phòng ban hoặc cả pháp nhân; không đặt thì dùng mặc định tập đoàn.", "Quay về mặc định: Thiết lập → Pháp nhân của tập đoàn → **Xóa cấu hình riêng** trên dòng pháp nhân." },
                new[] { "Ở chế độ hợp nhất, sửa cấu hình là sửa **mặc định tập đoàn** và ảnh hưởng mọi pháp nhân chưa ghi đè.", "Mã tự sinh số chứng từ luôn dùng chung (khác biệt nằm ở mã pháp nhân đứng đầu số)." },
                Array.Empty<GuideShot>()) with
            {
                Example = new[] { "Đứng ở **Tất cả pháp nhân**, vào **Hạn mức & ủy quyền duyệt**: hạn mức duyệt PR cấp Giám đốc mặc định 50 triệu cho cả tập đoàn.", "Chuyển sang **XYZ** (công ty xây dựng, giao dịch lớn), đặt hạn mức PR cấp Giám đốc **200 triệu** → **Lưu**.", "PR 120 triệu của XYZ chỉ cần Trưởng bộ phận duyệt; PR 120 triệu của ABC vẫn cần Giám đốc.", "Muốn XYZ về lại như tập đoàn: Pháp nhân của tập đoàn → **Xóa cấu hình riêng** ở dòng XYZ." },
            },
            new GuideSection("h-report", "Báo cáo hợp nhất theo pháp nhân", "Người dùng cấp tập đoàn; Quản trị", "So sánh và cộng gộp số liệu mua sắm giữa các pháp nhân.",
                new[] { "Mở **Báo cáo → Báo cáo hợp nhất theo pháp nhân** (hoặc nút pháp nhân → Báo cáo hợp nhất).", "Chọn **Năm**; mỗi dòng là một pháp nhân, dòng cuối là **Tổng cộng**.", "Bấm **Xuất Excel** để tải bảng ra Excel." },
                new[] { "Báo cáo bỏ qua bộ lọc pháp nhân đang chọn: luôn hiển thị mọi pháp nhân.", "Các báo cáo và Dashboard khác tự theo pháp nhân đang chọn (hoặc hợp nhất khi chọn Tất cả pháp nhân)." },
                new[] { Pm("consolidated", "Báo cáo hợp nhất theo pháp nhân", "Chọn năm báo cáo") }) with
            {
                Fields = new[]
                {
                    "Số PR / Giá trị PR|Đề nghị trong năm (không tính nháp, từ chối, hủy) và tổng dự toán|Trước VAT",
                    "Gói|Số gói mua sắm tạo trong năm (không tính hủy)|—",
                    "Số PO / Giá trị PO|Đơn hàng đặt trong năm (không tính nháp, hủy)|Giá trị gồm VAT",
                    "Hợp đồng / Giá trị HĐ|Hợp đồng ký trong năm (không tính đã chấm dứt)|Trước VAT",
                    "Đã chi|Tổng thực chi các đề nghị thanh toán đã chi trong năm|Sau khấu trừ phạt, tạm ứng, giữ lại",
                    "Ngân sách|Tổng ngân sách năm của pháp nhân|—",
                    "Tiết kiệm|Đường cơ sở trừ giá chọn, không tính khoản bị loại|—",
                },
            },
        });
}
