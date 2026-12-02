namespace EProcurement.Web.Infrastructure;

/// <summary>Các mục chi tiết bổ sung và chương "Tình huống mẫu theo giá trị" của sổ tay (số liệu theo cấu hình mặc định)</summary>
public static partial class GuideContent
{
    private static GuideSection[] SourceMore() => new[]
    {
        new GuideSection("rfq-eval", "Chào hàng cạnh tranh: mở, đánh giá và chọn nhà cung cấp", "Nhân viên mua hàng; tổ đánh giá; Giám đốc", "Từ lúc hết hạn nộp đến khi có nhà cung cấp trúng.",
            new[] { "Khi hết hạn nộp (hoặc mọi nhà cung cấp đã nộp), bấm **Mở báo giá**; giá chào được công khai, không nhập / sửa được nữa.", "Bấm **Đánh giá kỹ thuật**: đánh dấu từng báo giá **đạt / không đạt** và ghi nhận xét; báo giá không đạt bị loại khỏi xếp hạng.", "Bấm **So sánh & xếp hạng**: bảng so sánh giá từng dòng, điểm giá – kỹ thuật – tiến độ theo trọng số, kết quả xếp hạng.", "Chọn **nhà cung cấp đề xuất** (thường xếp hạng 1); nếu chọn khác xếp hạng 1 hoặc ít hơn 3 báo giá hợp lệ thì **bắt buộc nhập Lý do** để trình Giám đốc.", "Bấm **Trình duyệt kết quả**; Giám đốc **Duyệt** hoặc **Trả lại** (ý kiến bắt buộc khi trả lại).", "Sau khi duyệt: **Biên bản đánh giá** (in), **Thông báo KQ** gửi các nhà cung cấp, **Lập đơn hàng**." },
            new[] { "Phương pháp đánh giá và trọng số được chọn khi lập RFQ; không đổi sau khi đã mở báo giá." },
            new[] { Pm("rfqs", "Danh sách chào giá cạnh tranh – mở một hồ sơ để xem các bước") }) with
        {
            Fields = new[] { "Trọng số giá (%)|Tỷ trọng điểm giá|Cùng trọng số kỹ thuật và tiến độ cộng lại 100", "Trọng số kỹ thuật (%)|Tỷ trọng điểm kỹ thuật|—", "Trọng số tiến độ (%)|Tỷ trọng điểm giao hàng|—", "NCC đề xuất|Nhà cung cấp mua hàng đề xuất|Khác xếp hạng 1 thì phải giải trình", "Lý do trình duyệt|Vì sao cần Giám đốc quyết định|Bắt buộc khi ít hơn 3 báo giá hợp lệ hoặc đề xuất khác xếp hạng 1", "Mở báo giá lúc|Thời điểm công khai giá|Hệ thống ghi tự động" },
            Trouble = new[] { "Chưa đủ 3 báo giá hợp lệ|Vẫn trình được nhưng bắt buộc nêu lý do cho Giám đốc; hoặc gia hạn nộp và mời thêm.", "Muốn sửa báo giá sau khi mở|Không sửa được; nếu có sai sót chính đáng, hủy RFQ (có lý do) và lập lại." },
        },
        new GuideSection("tender-eval", "Đấu thầu: nhận hồ sơ, đánh giá, đàm phán, thẩm định, kết quả", "Mua hàng; tổ chuyên gia; người thẩm định; Giám đốc", "Các màn hình đánh giá sau khi đóng thầu.",
            new[] { "**Nhà thầu đăng ký / nhận HSMT** và **nộp HSDT** trên cổng; bộ phận mua hàng có thể nhập thay (liên danh, thầu phụ, năng lực) ở nút **Năng lực** của từng nhà thầu.", "**Mở thầu** đúng thời điểm đóng thầu; chọn **Đánh giá** để vào các bước: **Hợp lệ → Năng lực, kinh nghiệm → Kỹ thuật → Giá** (nếu hai túi hồ sơ, hồ sơ tài chính chỉ mở sau khi chấm kỹ thuật).", "**Hợp lệ:** tích Hợp lệ / không hợp lệ kèm lý do cho từng nhà thầu.", "**Năng lực:** hệ thống đối chiếu tự động kê khai của nhà thầu với ngưỡng đã đặt (hợp đồng tương tự, doanh thu, tài chính, nhân sự, thiết bị); tổ chuyên gia kết luận Đạt / Không đạt — **kết luận khác đề xuất phải giải trình**; có cảnh báo cơ cấu liên danh, thầu phụ.", "**Kỹ thuật:** chấm điểm theo bộ tiêu chí; dưới điểm tối thiểu thì không vào bước giá.", "**Giá:** nhà thầu không được hưởng ưu đãi bị **cộng thêm %** vào giá xếp hạng; hệ thống xếp hạng theo phương pháp đã chọn.", "**Đàm phán:** với nhà thầu xếp hạng 1, ghi biên bản đàm phán.", "**Thẩm định:** Giám đốc **giao thẩm định**; người thẩm định lập **báo cáo thẩm định** (bắt buộc có trước khi duyệt).", "**Duyệt kết quả:** Giám đốc duyệt, **thông báo kết quả**, đếm **thời hạn kiến nghị**; hết hạn mới ký hợp đồng." },
            new[] { "Gói xây lắp: dùng **So sánh BOQ** để xem đơn giá từng dòng giữa các nhà thầu, cảnh báo đơn giá thấp / cao bất thường." },
            Array.Empty<GuideShot>()) with
        {
            Fields = new[] { "Giá dự thầu (trước VAT)|Giá nhà thầu chào|Dùng để xếp hạng", "Giảm giá (%)|Giảm giá nhà thầu đề xuất|Trừ vào giá dự thầu", "VAT (%)|Thuế|—", "Thời gian giao (ngày), Hiệu lực HSDT (ngày)|Cam kết của nhà thầu|Đối chiếu với yêu cầu của HSMT", "Bảo đảm dự thầu (đ), Số bảo lãnh, Hiệu lực đến|Bảo lãnh dự thầu|Kiểm tra ở bước hợp lệ", "Hợp lệ|Kết luận hợp lệ hồ sơ|Bước 1", "Đạt năng lực, kinh nghiệm|Kết luận năng lực|Bước 2", "Được hưởng ưu đãi, Căn cứ ưu đãi|Ưu đãi trong nước|Nhà thầu không ưu đãi bị cộng % vào giá xếp hạng" },
            Trouble = new[] { "Không mở được hồ sơ giá|Chưa đến thời điểm mở, hoặc chưa chấm xong bước kỹ thuật (hai túi hồ sơ).", "Báo cần giải trình|Kết luận của tổ khác đề xuất của hệ thống: nhập giải trình rồi lưu." },
        },
        new GuideSection("prequal", "Sơ tuyển nhà cung cấp", "Mua hàng; Giám đốc; nhà cung cấp qua cổng", "Lập sẵn danh sách nhà cung cấp đủ năng lực cho một nhóm hàng.",
            new[] { "Vào **Sơ tuyển** → tạo đợt: nhập tên, **nhóm hàng**, phạm vi yêu cầu, **hạn nộp hồ sơ**, **hiệu lực kết quả (tháng)**, **điểm tối thiểu để đạt**; chèn tiêu chí từ bộ tiêu chí.", "**Phát hành** (Đang nhận hồ sơ): nhà cung cấp đăng ký, đính kèm hồ sơ pháp lý qua cổng.", "**Đánh giá**: chấm từng tiêu chí, kết luận **Đạt / Không đạt** theo điểm tối thiểu.", "Trình **Giám đốc duyệt kết quả**; sau khi duyệt, nhà cung cấp đạt có nhãn **“đạt sơ tuyển”** khi mời chào giá." },
            new[] { "Hết hiệu lực kết quả (số tháng đã đặt) thì cần sơ tuyển lại." },
            Array.Empty<GuideShot>()) with
        {
            Fields = new[] { "Số đợt|Mã đợt sơ tuyển, tự sinh (ST-năm-STT)|—", "Tên đợt sơ tuyển, Nhóm hàng|Phạm vi sơ tuyển|—", "Phạm vi, yêu cầu chung|Mô tả|—", "Hạn nộp hồ sơ|Hạn cuối nhận hồ sơ|—", "Hiệu lực kết quả (tháng)|Thời hạn kết quả có giá trị|—", "Điểm tối thiểu để đạt|Ngưỡng đạt|Dưới ngưỡng là không đạt" },
        },
        new GuideSection("auction", "Đấu giá ngược: lập phiên và theo dõi", "Nhân viên mua hàng; nhà cung cấp qua cổng", "Cho nhà cung cấp cạnh tranh giá trực tuyến trong khung giờ cố định.",
            new[] { "Vào **Đấu giá ngược** → tạo phiên: tiêu đề, phạm vi, **giá khởi điểm (trần)**, **bước giá tối thiểu**, **thời điểm bắt đầu / kết thúc dự kiến**.", "Đặt luật gia hạn: **gia hạn khi có giá chào trong … phút cuối**, **gia hạn mỗi lần (phút)**, **số lần gia hạn tối đa**; chọn có cho nhà cung cấp thấy **giá tốt nhất hiện tại** hay không.", "**Mời** tối thiểu 2 nhà cung cấp và **mở phiên**.", "Theo dõi giá chào theo thời gian thực ở chi tiết phiên; phiên **tự gia hạn** nếu có giá sát giờ đóng.", "Sau khi kết thúc, **chọn nhà cung cấp trúng**: hệ thống ghi tiết kiệm = giá khởi điểm − giá trúng và có thể lập đơn hàng." },
            new[] { "Giá chào phải thấp hơn giá hiện tại ít nhất một bước giá tối thiểu và không vượt giá khởi điểm." },
            Array.Empty<GuideShot>()) with
        {
            Fields = new[] { "Giá khởi điểm (trần)|Giá cao nhất được chào|Giá chào ≤ trần", "Bước giá tối thiểu|Mức giảm tối thiểu mỗi lần chào|—", "Gia hạn khi có giá chào trong … phút cuối|Vùng thời gian chống đặt giá phút chót|Giá chào trong vùng này kích hoạt gia hạn", "Gia hạn mỗi lần (phút), Số lần gia hạn tối đa|Quy tắc gia hạn|Hết số lần thì phiên đóng", "Cho NCC thấy giá tốt nhất hiện tại|Bật / tắt|Mặc định chỉ thấy hạng và giá của mình" },
        },
    };

    private static GuideSection[] ContractMore() => new[]
    {
        new GuideSection("contract-post", "Điều khoản chuẩn, nghĩa vụ, KPI, gia hạn và ngoại tệ", "Nhân viên mua hàng; Kế toán; Giám đốc", "Quản lý hợp đồng sau khi ký.",
            new[] { "**Điều khoản chuẩn** (Hợp đồng & thanh toán → Điều khoản chuẩn): thư viện 12 điều khoản đã được pháp chế duyệt, mỗi điều khoản có **mức rủi ro** và cờ **bắt buộc**; đổi nội dung điều khoản thì tăng **phiên bản**, hợp đồng đã chèn giữ bản cũ.", "**Trong hợp đồng** (nút Điều khoản, nghĩa vụ & KPI): **chèn điều khoản** chuẩn; sửa nội dung khác bản chuẩn → hệ thống đánh dấu và **bắt buộc nêu lý do**; điều khoản rủi ro cao cần pháp chế xem xét; hợp đồng **thiếu điều khoản bắt buộc** bị cảnh báo.", "**Nghĩa vụ:** thêm nghĩa vụ của hai bên (bảo đảm thực hiện, báo cáo định kỳ, cung cấp mặt bằng…), **bên thực hiện**, **hạn**, **lặp lại (tháng)**; đánh dấu Hoàn thành / Miễn; nghĩa vụ lặp lại tự sinh kỳ kế tiếp; sắp đến hạn có nhắc.", "**KPI / SLA:** khai chỉ số, mục tiêu; nhập kết quả theo kỳ; kỳ **không đạt** cho **gợi ý phạt** hiển thị ở trang quyết toán.", "**Gia hạn:** hợp đồng sắp hết hạn vào **Gia hạn hợp đồng** đúng ngày báo trước (đặt riêng từng hợp đồng); người phụ trách và Giám đốc nhận nhắc; ghi **quyết định** (gia hạn / mời thầu lại / kết thúc) kèm căn cứ.", "**Ngoại tệ:** hợp đồng ngoại tệ khai ngoại tệ, giá trị, **tỷ giá khi ký**; nhập tỷ giá hằng ngày ở **Tỷ giá ngoại tệ**; vị thế = phần chưa thanh toán × (tỷ giá hiện tại − tỷ giá khi ký). Giá trị hợp đồng luôn quy VND." },
            new[] { "Trạng thái nghĩa vụ: **Đang chờ → Đã hoàn thành** hoặc **Miễn / hủy**." },
            Array.Empty<GuideShot>()) with
        {
            Fields = new[] { "Báo trước hết hạn (ngày)|Số ngày nhắc trước khi hợp đồng hết hạn|Đặt riêng từng hợp đồng", "Quyết định khi hết hạn|Gia hạn / mời thầu lại / kết thúc|Ghi kèm căn cứ", "Nghĩa vụ|Nội dung việc phải làm|—", "Bên thực hiện|Bên có nghĩa vụ|—", "Hạn|Ngày phải hoàn thành|Có nhắc trước (mặc định 7 ngày)", "Lặp lại (tháng)|Chu kỳ lặp|Tự sinh kỳ kế tiếp khi hoàn thành" },
        },
        new GuideSection("framework", "Hợp đồng khung và đặt hàng theo đợt", "Nhân viên mua hàng", "Đặt hàng nhiều lần theo đơn giá đã chọn qua đấu thầu.",
            new[] { "Khi ký hợp đồng, chọn **Hợp đồng khung** (đặt hàng nhiều đợt sau khi ký).", "Người đề nghị mở PR và chọn **Hợp đồng khung**: đơn giá đã chọn, **không chào giá lại**.", "Mua hàng vào **Mua theo hợp đồng khung** → **Lập đơn đặt hàng theo hợp đồng**; mỗi đợt sinh một PO.", "Theo dõi khối lượng đã đặt / còn lại trên hợp đồng." },
            new[] { "Hợp đồng không phải khung: ký xong hệ thống tạo **đơn mua hàng nháp cho toàn bộ hợp đồng**." },
            Array.Empty<GuideShot>()),
    };

    private static GuideSection[] OrderMore() => new[]
    {
        new GuideSection("po-direct", "Mua sắm trực tiếp (mua thêm theo PO trước)", "Nhân viên mua hàng", "Mua thêm từ đúng nhà cung cấp đã có đơn trước, không chào giá lại.",
            new[] { "Từ gói có **PO tham chiếu hợp lệ**, bấm **Lập đơn mua sắm trực tiếp**.", "Màn hình lập đơn hiện căn cứ: số PO tham chiếu, ngày đặt, **mặt hàng**, **đơn giá tối đa**, **còn được mua (≤ …)**.", "Nhà cung cấp phải là nhà cung cấp của PO tham chiếu; nhập số lượng (không vượt phần còn được mua).", "Nếu có dòng đơn giá **cao hơn** PO tham chiếu: bắt buộc nhập **Lý do vượt giá tham chiếu**, đơn sẽ trình Giám đốc duyệt.", "**Lưu & trình duyệt**." },
            new[] { "Điều kiện mặc định: PO tham chiếu đặt trong **12 tháng**; tổng khối lượng mua thêm **≤ 130%** khối lượng PO tham chiếu." },
            Array.Empty<GuideShot>()),
    };

    private static GuideSection[] VendorsMore() => new[]
    {
        new GuideSection("vendor-eval", "Đánh giá và xếp loại nhà cung cấp", "Nhân viên mua hàng", "Đánh giá định kỳ để chọn nhà cung cấp tốt hơn.",
            new[] { "Vào **Đánh giá nhà cung cấp** → chọn nhà cung cấp → tạo phiếu đánh giá.", "Chấm điểm thang **1–5** cho từng tiêu chí (chất lượng, tiến độ, giá, dịch vụ… do Quản trị đặt, kèm hướng dẫn chấm).", "Lưu phiếu: điểm tổng hợp = **trung bình có trọng số**; hệ thống xếp loại **A / B / C** theo ngưỡng.", "Lịch sử đánh giá hiển thị trong hồ sơ nhà cung cấp (ngày, chất lượng, tiến độ, giá, dịch vụ, nhận xét)." },
            new[] { "Nhà cung cấp chưa có phiếu đánh giá được xếp loại theo tỷ lệ **giao đúng hạn** và **hàng đạt**." },
            Array.Empty<GuideShot>()),
        new GuideSection("vendor-register", "Đăng ký nhà cung cấp mới", "Nhân viên mua hàng", "Thêm nhà cung cấp vào hệ thống và thẩm định.",
            new[] { "Vào **Nhà cung cấp** → **+ Đăng ký NCC**: nhập tên, mã số thuế, địa chỉ, điện thoại, người liên hệ, tài khoản ngân hàng, điều khoản thanh toán, lĩnh vực kinh doanh và **nhóm hàng cung cấp**.", "Trạng thái ban đầu **Chờ thẩm định**; kiểm tra hồ sơ pháp lý, **xác minh** từng hồ sơ (Đạt / Không), rồi đổi sang **Đã phê duyệt**.", "Cấp tài khoản cổng: nhà cung cấp tự đăng ký hoặc bạn **Xác nhận** tài khoản ở trang chi tiết (có thể Khóa / Mở khóa)." },
            new[] { "Chỉ nhà cung cấp **Đã phê duyệt** được mời báo giá và đặt hàng." },
            Array.Empty<GuideShot>()),
    };

    private static GuideChapter Recipes() => new("recipes", "Tình huống mẫu theo giá trị", "clipboard",
        "Chọn đúng quy trình theo giá trị và tính chất nhu cầu. Số liệu theo cấu hình mặc định (đồng, trước VAT); đơn vị bạn có thể đã chỉnh.", new[]
        {
            new GuideSection("r-small", "Mua hàng nhỏ, đã có nhà cung cấp quen (dưới 50 triệu)", "Người đề nghị → Trưởng bộ phận → Mua hàng", "Đường ngắn nhất cho nhu cầu nhỏ.",
                new[] { "Người đề nghị lập **PR** (dưới 50 triệu: chỉ cần **Trưởng bộ phận** duyệt).", "Mua hàng nhận PR đã duyệt, gom vào **gói**; chọn hình thức theo giá: dưới hạn mức chỉ định thầu (100 triệu) có thể **Chỉ định thầu** hoặc **Mua sắm trực tiếp** nếu có PO tham chiếu hợp lệ.", "Lập **tờ trình chỉ định** hoặc **đơn mua sắm trực tiếp** → Giám đốc duyệt (nếu cần) → **PO** gửi nhà cung cấp.", "Nhận hàng → hóa đơn → thanh toán." },
                new[] { "Không chia nhỏ gói để lọt dưới hạn mức: hệ thống cộng dồn các tờ trình cùng nhà cung cấp / nhóm hàng trong 90 ngày và cảnh báo Giám đốc." },
                Array.Empty<GuideShot>()),
            new GuideSection("r-medium", "Mua thiết bị 100 triệu – 5 tỷ (chào hàng cạnh tranh)", "Cả chuỗi", "Cạnh tranh giá giữa ít nhất 3 nhà cung cấp.",
                new[] { "**PR** → Trưởng bộ phận + **Giám đốc** duyệt (vượt 50 triệu).", "Mua hàng **gom gói**, chọn lĩnh vực, nguồn vốn, hình thức **Chào hàng cạnh tranh** (hệ thống gợi ý khi dự toán ≤ 5 tỷ); **đánh giá rủi ro**; **KHLCNT** → Giám đốc duyệt.", "Lập **RFQ**, mời **≥ 3** nhà cung cấp (ưu tiên có nhãn đạt sơ tuyển), hạn nộp **≥ 5 ngày làm việc**; **phát hành**.", "Đến hạn **Mở báo giá** → **Đánh giá kỹ thuật** → **So sánh & xếp hạng** → trình Giám đốc → **Thông báo KQ**.", "**PO** (Giám đốc duyệt nếu vượt 100 triệu) → nhận hàng → hóa đơn → đối chiếu ba bên → thanh toán." },
                new[] { "Có ít hơn 3 báo giá hợp lệ: vẫn trình được nhưng phải nêu lý do cho Giám đốc." },
                Array.Empty<GuideShot>()),
            new GuideSection("r-large", "Gói lớn trên 5 tỷ hoặc xây lắp (đấu thầu rộng rãi)", "Cả chuỗi", "Đấu thầu đầy đủ, có hợp đồng.",
                new[] { "**PR / Kế hoạch năm** → **Gói mua sắm**; với xây lắp lập **BOQ** và phân tích đơn giá theo định mức.", "**Đánh giá rủi ro gói**; **KHLCNT** → Giám đốc duyệt.", "Lập **HSMT** (tiêu chí, yêu cầu năng lực, ưu đãi, thời điểm đóng thầu đạt **mốc thời gian theo luật**) → **Trình duyệt** → Giám đốc **Duyệt & phát hành**.", "Nhà cung cấp hỏi đáp và nộp **HSDT**; đến giờ **Mở thầu**; đánh giá **hợp lệ → năng lực → kỹ thuật → giá**.", "**Đàm phán** → **Thẩm định** → Giám đốc **duyệt kết quả** → thông báo, chờ hết **thời hạn kiến nghị**.", "**Ký hợp đồng** (BOQ, điều khoản chuẩn, bảo đảm thực hiện) → thực hiện: PO theo đợt / nghiệm thu khối lượng → thanh toán → **quyết toán, hoàn trả giữ lại, thanh lý**." },
                new[] { "Thời gian chuẩn bị HSDT tối thiểu: 18 ngày (trong nước), 35 ngày (quốc tế); gói quy mô nhỏ 9 / 18 ngày." },
                Array.Empty<GuideShot>()),
            new GuideSection("r-urgent", "Mua khẩn cấp hoặc độc quyền", "Mua hàng → Giám đốc", "Chỉ định khi không thể cạnh tranh.",
                new[] { "Lập **PR** mức độ **Khẩn cấp**; duyệt như bình thường.", "Gói → **Chỉ định thầu**; trong tờ trình chọn **căn cứ** khẩn cấp / độc quyền / tương thích và **đính kèm tài liệu chứng minh** (bắt buộc trước khi trình).", "Giá sau thương thảo vượt 100 triệu chỉ được khi **khẩn cấp**; Giám đốc duyệt tờ trình, xem cảnh báo chia nhỏ gói nếu có.", "Được duyệt → **PO** → nhận hàng → thanh toán." },
                new[] { "Gói rủi ro cao (≥ 40 điểm) phải có biện pháp kiểm soát; hình thức không cạnh tranh làm tăng điểm rủi ro." },
                Array.Empty<GuideShot>()),
            new GuideSection("r-framework", "Mua lặp lại theo hợp đồng khung", "Người đề nghị; Mua hàng", "Đặt nhiều đợt với đơn giá đã chọn.",
                new[] { "Hợp đồng khung đã ký (đấu thầu trước đó).", "Người đề nghị lập PR chọn **Hợp đồng khung** → duyệt như thường.", "Mua hàng **Mua theo hợp đồng khung** → lập **PO** từng đợt.", "Nhận hàng → hóa đơn → thanh toán; theo dõi khối lượng còn lại trên hợp đồng." },
                None, Array.Empty<GuideShot>()),
            new GuideSection("r-restock", "Bổ sung hàng tồn kho", "Mua hàng", "Đặt lại khi hàng chạm điểm đặt.",
                new[] { "Vào **Tồn kho & đặt hàng lại**, lọc mặt hàng được tô màu (chạm điểm đặt hoặc dưới tồn an toàn).", "Chọn các mặt hàng → **Lập đề nghị mua bổ sung** → PR nháp được tạo.", "Kiểm tra số lượng (theo **lô đặt**), bổ sung diễn giải → **Lưu & gửi duyệt** → theo quy trình thường." },
                None, Array.Empty<GuideShot>()),
        });
}
