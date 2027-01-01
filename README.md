# E-Procurement — ASP.NET Core 10 MVC + SQL Server

Hệ thống mua sắm điện tử cơ bản, số hóa quy trình từ đề nghị mua hàng đến nhận hàng và đánh giá nhà cung cấp.

```
Đề nghị mua hàng (PR) → Trưởng bộ phận duyệt → (vượt ngưỡng) Giám đốc duyệt
   → Yêu cầu báo giá (RFQ, mời ≥ 3 NCC) → Nhập báo giá → So sánh → Chọn NCC
   → Đơn mua hàng (PO) → (vượt ngưỡng) Giám đốc duyệt → Gửi NCC
   → Nhận hàng (GRN, nhiều đợt, đạt / không đạt) → PR hoàn tất → Đánh giá NCC
```

## 1. Tính năng

| Module | Chức năng chính |
|---|---|
| Dashboard | Trang chủ dạng **widget cấu hình được**: kéo thả / thêm / xóa / đổi độ rộng, tham số riêng (số tháng, số dòng), đưa **báo cáo động đã lưu** lên dạng bảng hoặc biểu đồ; xem trước số liệu ngay khi chỉnh, kéo bằng chuột hoặc cảm ứng; lưu theo người dùng (có thể riêng từng pháp nhân), quản trị đặt mặc định theo vai trò và có thể áp cho cả người đã tự tùy chỉnh. Có sẵn: việc cần làm, chứng từ chờ duyệt, PR chờ mua, RFQ đang mở, PO trễ, hóa đơn quá hạn, giá trị mua tháng / năm, tiết kiệm, chi tiêu theo tháng / nhóm hàng, top NCC, đề nghị của tôi, đơn chờ giao |
| Ứng dụng điện thoại (Flutter) | Mã ở `mobile/`: việc cần làm và số liệu; **thêm thanh toán, hóa đơn, kế hoạch năm, chuyển ngân sách, phụ lục / quyết toán / điều chỉnh giá hợp đồng**; ký bằng vân tay, khóa ứng dụng, duyệt hàng loạt, ủy quyền, tiếng Anh, chế độ tối, máy tính bảng, kiểm tra phiên bản, tự báo lỗi (xem `docs/VAN-HANH.md` mục 29); **nhận hàng bằng quét mã vạch mặt hàng / QR đơn hàng** (mục 30); duyệt có ký mật khẩu đề nghị, đơn hàng, kết quả chào hàng, chỉ định thầu, kế hoạch & kết quả đấu thầu, kế hoạch lựa chọn nhà thầu, sơ tuyển, bảng giá; **lập / sửa đề nghị**; **đổi mật khẩu**; **thông báo trên máy** (không dùng dịch vụ đẩy ngoài); chọn pháp nhân. API `/api/mobile` dùng mã Bearer (hỗ trợ 2FA), dùng chung quy tắc với web. Thiết bị đăng nhập, xác thực hai lớp, tệp đính kèm, xem khi mất mạng, bấm thông báo mở hồ sơ, bản phát hành ký khóa riêng. Chạy thử: `mobile/README.md` |
| Đề nghị mua hàng (PR) | Tạo nhiều dòng (chọn từ danh mục hoặc hàng ngoài danh mục), dự toán tự tính; lưu nháp / gửi duyệt; duyệt 2 cấp theo ngưỡng; từ chối bắt buộc lý do; hủy; thanh tiến trình + nhật ký phê duyệt; **đính kèm tệp**, **sao chép** đề nghị cũ, **lặp định kỳ** (tự tạo nháp) |
| Luồng duyệt | Quản trị tự đặt các bước duyệt đề nghị và đơn hàng theo pháp nhân, phòng ban, nhóm hàng, giá trị: nhiều cấp, song song (tất cả / chỉ cần một), giao vai trò hoặc đích danh, **tự chuyển cấp khi quá hạn**; không cấu hình thì theo quy tắc mặc định (`docs/VAN-HANH.md` mục 33) |
| Gói mua sắm & KHLCNT | Gom 1 hoặc nhiều PR đã duyệt thành **gói mua sắm** (giá gói, nguồn vốn, hình thức + gợi ý theo hạn mức / PO tham chiếu, phương thức, loại HĐ, thời gian); **kế hoạch lựa chọn NCC** gồm nhiều gói, Giám đốc ký duyệt, in tờ trình / quyết định. Chỉ gói đã duyệt mới được lập hồ sơ chào giá chỉ định / chào giá cạnh tranh / HSMT / đơn mua sắm trực tiếp; dòng hàng lấy từ tất cả PR trong gói. Dữ liệu cũ tự sinh gói + KHLCNT "chuyển đổi" |
| Lĩnh vực gói & hạn mức theo loại mua sắm | Mỗi gói có **lĩnh vực** (danh mục dùng chung "Lĩnh vực gói": Hàng hóa, Dịch vụ phi tư vấn, Dịch vụ tư vấn, Xây lắp, Thiết bị & phần mềm CNTT, Bảo trì – sửa chữa, Hỗn hợp), bắt buộc chọn khi lập gói (tự gợi ý từ nội dung đề nghị; gói cũ được gán tự động), hiển thị ở danh sách / chi tiết gói và lọc được ở Gói mua sắm, Tiến độ gói. Thiết lập → Hạn mức & thời gian gói: **bộ hạn mức riêng cho từng lĩnh vực** (mặc định có sẵn bộ Xây lắp thời gian thực hiện dài hơn); lĩnh vực chưa có bộ riêng dùng bộ "Mặc định". **Hạn mức theo hình thức mua sắm** (mua trực tiếp, chào hàng cạnh tranh, chỉ định thầu, đấu thầu rộng rãi): mỗi bộ có thể gắn lĩnh vực và / hoặc hình thức; gói dùng bộ cụ thể nhất có sẵn theo thứ tự lĩnh vực + hình thức → lĩnh vực → hình thức → Mặc định (mặc định có sẵn bộ cho cả 4 hình thức, càng cạnh tranh thì giai đoạn lựa chọn NCC càng dài). Ô tiền (giá gói, giá gói tối đa của hạn mức, đơn giá BOQ, giá phát sinh) **tự định dạng 1.000.000 khi gõ** và gửi số thuần lên máy chủ |
| Tiến độ gói & hạn mức thời gian | Mỗi gói đi qua 6 giai đoạn: lập gói → duyệt KHLCNT → lựa chọn NCC → ký hợp đồng & đặt hàng → thực hiện (giao nhận & nghiệm thu) → thanh toán; trạng thái được suy ra từ dữ liệu thật (KHLCNT, hồ sơ chọn NCC, hợp đồng, đơn hàng, phiếu nhận, thanh toán, nhật ký phê duyệt). **Thiết lập → Hạn mức & thời gian gói** (Admin): các hạn mức theo giá gói (mặc định nhỏ ≤ 100 triệu & vừa ≤ 1 tỷ & lớn ≤ 5 tỷ & rất lớn) với số ngày cho từng giai đoạn; giai đoạn sau tính từ lúc giai đoạn trước xong. Menu **Kế hoạch & đề nghị → Tiến độ gói**: chip đếm số gói theo giai đoạn & đúng tiến độ & sắp đến hạn & quá hạn, thanh các giai đoạn từng gói (xanh đúng hạn, vàng xong nhưng trễ, xanh dương đang làm, đỏ quá hạn), hạn giai đoạn và số ngày trễ; trang chi tiết gói có bảng tiến độ từng giai đoạn (kế hoạch & thực tế, trễ bao nhiêu ngày). **Cảnh báo tự động** (Thiết lập → Cảnh báo): "Gói sắp đến hạn giai đoạn" nhắc người phụ trách và thành viên gói trước N ngày; "Gói quá hạn giai đoạn" cảnh báo người phụ trách, thành viên và Giám đốc, nhắc lại mỗi tuần, có ngày ân hạn |
| Tiến độ từng bước gói thầu & chào giá | Gói thầu 10 bước (lập HSMT → … → ký hợp đồng), chào giá cạnh tranh 7 bước (phát hành → hạn nộp → mở báo giá → chào giá cuối → đề xuất → duyệt → đặt hàng) + **bước bổ sung**; số ngày từng bước cấu hình được, mốc hoàn thành lấy từ dữ liệu chứng từ, hạn riêng từng chứng từ, trang tổng hợp và cảnh báo quá hạn bước (VAN-HANH mục 84) |
| Tiêu chí mẫu theo lĩnh vực & trường tùy biến | Bộ tiêu chí gắn **lĩnh vực** (kỹ thuật / năng lực / **tài chính**) được nạp sẵn khi lập gói thầu đúng lĩnh vực (mục 83); **trường tùy biến** cho gói, đề nghị, gói thầu, hợp đồng, NCC với **thiết kế form kéo thả**, lọc và cột trên danh sách, xuất Excel, báo cáo động, ứng dụng điện thoại (mục 85) |
| Luồng duyệt đề nghị thanh toán | Luồng duyệt cấu hình (nhiều cấp, song song, SLA, chuyển cấp) cho **đề nghị thanh toán** theo phòng ban, nhóm hàng, số thực chi; hộp Chờ tôi duyệt, thông báo, ứng dụng điện thoại (mục 86) |
| Luồng duyệt tờ trình chỉ định, kế hoạch mua sắm, KHLCNT | Cùng bộ máy luồng duyệt cho **tờ trình chỉ định thầu**, **kế hoạch mua sắm năm** và **kế hoạch lựa chọn NCC**: khớp theo phòng ban, nhóm hàng, giá trị; tự bỏ bước người trình đang giữ; hộp thư, thông báo, điện thoại (mục 87) |
| BOQ phân cấp | Bảng khối lượng nhiều cấp cho từng gói mua sắm (từ trang chi tiết gói → "Lập & sửa BOQ"): hạng mục → công việc → chi tiết (tối đa 8 cấp), mã tự đánh 1, 1.1, 1.1.1…; dòng nhóm tự cộng dồn từ dòng con, dòng lá = khối lượng × đơn giá. Thêm dòng con, sửa, xóa cả nhánh, lên & xuống, thụt vào & lùi ra, thu gọn & mở nhánh; **nhập** dán từ Excel & CSV (Tab hoặc `;`, mã quyết định cấp) hoặc nạp BOQ mẫu, **xuất CSV** nhập lại được; "Áp tổng BOQ vào giá gói" và cảnh báo lệch giá gói. Chỉ sửa khi gói ở trạng thái Nháp và theo quyền theo gói; các trạng thái khác chỉ xem. **Đấu thầu theo BOQ**: gói thầu tạo từ gói có BOQ tự sinh dòng từ các dòng lá của BOQ (giữ mã và hạng mục cha); nhà thầu chào đơn giá từng dòng trên cổng NCC; sau khi mở thầu, trang "So sánh giá theo BOQ" (gói thầu → Kết quả đánh giá) hiển thị ma trận dòng × nhà thầu: giá thấp nhất từng dòng, lệch so với dự toán, cảnh báo đơn giá thấp (&lt; 70%) / cao (&gt; 130%) bất thường hoặc thiếu giá, cộng dồn theo hạng mục, xuất CSV. **BOQ trong hợp đồng & nghiệm thu khối lượng**: hợp đồng ký từ gói thầu theo BOQ giữ nguyên cây BOQ với đơn giá trúng thầu; trang hợp đồng có bảng tiến độ (KL hợp đồng / đã nghiệm thu / %) và nút "Lập nghiệm thu khối lượng": mỗi đợt nhập khối lượng hoàn thành từng dòng, lũy kế không được vượt khối lượng hợp đồng; biên bản phải được người khác (Giám đốc / nhân viên mua hàng khác) xác nhận; kế toán "Đề nghị thanh toán" theo khối lượng đã nghiệm thu (gồm VAT, tự khấu trừ tạm ứng theo tỷ lệ, chặn vượt giá trị hợp đồng) → Giám đốc duyệt → chi như các đề nghị thanh toán khác. **Cơ cấu giá & phiên bản BOQ**: mỗi dòng có thể nhập cơ cấu đơn giá vật liệu / nhân công / máy thi công (đơn giá = tổng ba thành phần); mục "Cơ cấu chi phí" tính chi phí trực tiếp → chi phí chung → lợi nhuận / thu nhập chịu thuế tính trước → dự phòng → giá trị trước VAT (áp vào giá gói) → VAT → tổng cộng, kèm tách vật liệu / nhân công / máy; nhập BOQ từ **file Excel `.xlsx`** (sheet đầu, đọc trực tiếp không cần thư viện ngoài), CSV hoặc dán văn bản với các cột tùy chọn Vật liệu / Nhân công / Máy, có BOQ xây dựng mẫu; BOQ được **lưu phiên bản** tự động trước khi thay thế, khôi phục hoặc lập gói thầu (và lưu tay), có trang so sánh phiên bản với BOQ hiện tại (thêm / xóa / sửa, chênh lệch thành tiền) và khôi phục. **Khối lượng phát sinh**: trang hợp đồng → "Điều chỉnh khối lượng" lập phụ lục sửa khối lượng từng dòng BOQ và / hoặc thêm dòng phát sinh dưới một hạng mục (mã tự đánh), giá trị chênh lệch tự tính theo đơn giá hợp đồng; khối lượng mới không được thấp hơn khối lượng đã nghiệm thu; Giám đốc duyệt phụ lục như các phụ lục khác, khi duyệt hệ thống áp dụng khối lượng mới, cộng giá trị hợp đồng, giữ khối lượng gốc để so sánh (KL ban đầu / hiện hành / chênh lệch) và nghiệm thu, thanh toán theo khối lượng mới. **Giá dự toán – giá chọn – giá thực tế theo gói mua sắm** (mọi hình thức: đấu thầu, chào hàng cạnh tranh, chỉ định thầu, mua trực tiếp): menu Kế hoạch & đề nghị → "Dự toán – thực tế" (tổng hợp các gói đã chọn được NCC, lọc theo hình thức / lĩnh vực, thẻ tiết kiệm so với dự toán theo từng hình thức) và nút "Dự toán – thực tế" trên trang gói mua sắm (gói thầu, hợp đồng chuyển về đây): giá gói, dự toán (BOQ hoặc dòng đề nghị), giá chọn (giá trúng thầu / báo giá được chọn / giá chỉ định sau thương thảo / giá trị đơn hàng, ± dự toán), hợp đồng hoặc đơn hàng, giá hợp đồng hiện hành (kể cả phụ lục), thực tế (khối lượng đã thực hiện × đơn giá hợp đồng – theo nghiệm thu khối lượng với hợp đồng BOQ, theo hàng đã nhận đạt với hợp đồng hàng hóa – so với dự toán của đúng phần đã làm), tiến độ giá trị, thực chi / chờ chi (hợp đồng khung: thêm giá trị đã đặt hàng so với hạn mức hợp đồng, thực tế tính từ hàng đã nhận qua các đơn đặt hàng theo đợt); so sánh từng dòng, dòng phát sinh được đánh dấu, xuất CSV |
| Quản lý nguồn cung | **Sơ tuyển NCC** theo nhóm hàng (tiêu chí bắt buộc + chấm điểm, NCC nộp hồ sơ trên cổng, chấm, Giám đốc ký duyệt; NCC đạt được ưu tiên mời chào giá, NCC chờ thẩm định chuyển Đã duyệt) + danh sách NCC tự đăng ký chờ thẩm định · **Đánh giá NCC**: bảng xếp loại A/B/C/D từ phiếu đánh giá + % đúng hạn + % hàng không đạt, đánh giá định kỳ theo quý có gợi ý điểm · **Ngân hàng giá**: đơn giá từ đơn hàng, báo giá, HSDT, chỉ định, hợp đồng và **Lịch sử giá** nhập tay (menu Ngân hàng giá → Lịch sử giá: nguồn giá – khảo sát, website, công bố giá, giá chọn thầu, giá hợp đồng –, nhà cung cấp, mã hàng hóa dịch vụ, ĐVT, mã phụ, loại tiền tệ, đơn giá vật tư + thuế suất, đơn giá thi công / dịch vụ + thuế suất, mốc thời gian, gói thầu / hợp đồng liên quan, vùng, ghi chú; xem / thêm / sửa / lọc; giá VND đưa vào thống kê theo mặt hàng, ngoại tệ chỉ lưu) · **Bảng giá tiêu chuẩn**: giá chuẩn + giá trần theo thời kỳ, đề xuất từ ngân hàng giá, Giám đốc ký duyệt, thay giá tham khảo; PO vượt giá trần bắt buộc lý do + Giám đốc duyệt · 3 báo cáo nguồn cung |
| Chờ tôi duyệt | Hộp duyệt tập trung: Trưởng bộ phận duyệt PR phòng mình; Giám đốc duyệt PR & PO vượt ngưỡng ngay trên danh sách |
| Danh mục hàng hóa | Mã, nhóm hàng, đơn vị, giá tham khảo, quy cách, thương hiệu, xuất xứ |
| Danh mục dùng chung | 16 loại: phòng ban, đơn vị tính, điều khoản thanh toán, loại hợp đồng, địa điểm giao hàng, ngân hàng, thời hạn bảo hành, đơn vị tiền tệ, nguồn vốn, loại đơn hàng, tổ triển khai, quyết định (chèn nhanh làm căn cứ KHLCNT / bảng giá), lĩnh vực kinh doanh (NCC), xếp loại NCC (thang điểm dùng cho Đánh giá NCC), xuất xứ, thương hiệu; kèm lối tắt tới hàng hóa, nhóm hàng, NCC, nhân viên; đổi tên một giá trị thì dữ liệu gốc đang dùng tên cũ cập nhật theo |
| Menu & giao diện | Menu gom 7 nhóm (Kế hoạch & yêu cầu, Lựa chọn NCC, Hợp đồng & thanh toán, Nguồn cung, Báo cáo, Danh mục, Hệ thống), chế độ gọn chỉ mở một nhóm. Trang Giao diện (menu người dùng): vị trí menu trái / phải / ngang trên / ngang dưới, màu chủ đạo (12 màu + màu tùy chọn), menu tối / sáng, font (hệ thống hoặc font web), cỡ chữ 12–17px; xem trước ngay, lưu theo từng người dùng; Quản trị đặt giao diện mặc định toàn hệ thống |
| Song ngữ Việt – Anh | 2 lá cờ trên thanh trên cùng, trang đăng nhập và cổng NCC; lựa chọn nhớ theo trình duyệt (cookie). Đã dịch: khung trang nội bộ (menu, thanh trên, đăng nhập, Dashboard, tên trạng thái, vai trò, tiêu đề trang) và toàn bộ cổng nhà cung cấp (màn hình, thông báo, lỗi nhập liệu). Chỉ đổi ngôn ngữ hiển thị, định dạng số / tiền / ngày giữ kiểu Việt Nam; dữ liệu người dùng nhập không dịch. Từ điển: `Infrastructure/I18n.En.cs` – câu chưa dịch tự hiện tiếng Việt, dịch thêm bằng cách bọc `@L["..."]` / `I18n.T("...")` và thêm một dòng vào từ điển |
| Thiết lập | Trang tổng quan Thiết lập; **thiết lập phân quyền** (ma trận chức năng × vai trò, chỉ thu hẹp quyền mặc định, áp cả menu và truy cập trực tiếp); **quyền theo gói thầu** (Phụ trách / Thành viên / Chỉ xem – gói đã phân quyền chỉ người được giao sửa); **bộ tiêu chí đánh giá** dùng lại (sơ tuyển, HSDT năng lực / kỹ thuật, báo giá) – chèn vào đợt sơ tuyển và hồ sơ mời thầu; **tiêu chí đánh giá NCC** (tên, trọng số, hướng dẫn chấm – điểm tổng hợp có trọng số); **cảnh báo** (bật / tắt, ngưỡng 11 loại nhắc hạn); **email** (SMTP trên web, gửi thử); **mẫu thông báo** (mẫu email có mã chèn, bật / tắt kênh theo loại chứng từ); **mã tự sinh** (mẫu số chứng từ {MA}/{YYYY}/{MM}/{STT}…); **phân cấp hàng hóa** (cây nhóm hàng nhiều cấp, lọc hàng hóa gồm nhóm con); **biểu mẫu** (thư viện file mẫu, thông tin công ty + quốc hiệu trên bản in) |
| Cơ cấu tổ chức | Cây đơn vị Công ty → Khối / Chi nhánh → Phòng ban → Tổ (mã, loại, trưởng đơn vị, trung tâm chi phí); dạng cây và sơ đồ tổ chức; chi tiết đơn vị: đơn vị cấp dưới, nhân sự, số liệu gộp (đề nghị, ngân sách, đã đặt hàng), chuyển người dùng vào đơn vị. Tên đơn vị = phòng ban dùng trong toàn hệ thống (danh mục Phòng ban tự đồng bộ, đổi tên lan sang người dùng / đề nghị / ngân sách / kế hoạch / hạn mức). Luồng duyệt giữ theo phòng ban. Báo cáo lọc theo khối / chi nhánh gộp cả đơn vị cấp dưới. Lần nâng cấp đầu tự dựng cây từ các phòng ban đang dùng |
| Nhà cung cấp | Hồ sơ NCC, MST không trùng, nhóm hàng cung cấp, trạng thái (chờ thẩm định / đã duyệt / tạm ngưng / danh sách đen), điểm đánh giá, lịch sử PO và tham gia báo giá, tỷ lệ trúng thầu |
| Yêu cầu báo giá (RFQ) | Lập từ PR đã duyệt; gợi ý NCC đã phê duyệt theo nhóm hàng (sắp theo điểm); bắt buộc tối thiểu N NCC; in thư mời báo giá; nhập báo giá từng NCC (đơn giá, VAT, thời gian giao, bảo hành, thanh toán); **chia kết quả cho nhiều NCC** theo mặt hàng hoặc số lượng, có phương án tính sẵn để so sánh, giá theo số lượng; chuyển phần của NCC từ chối cho NCC khác hoặc mời bổ sung; sửa / thu hồi RFQ (`docs/VAN-HANH.md` mục 34) |
| So sánh báo giá | Ma trận dòng hàng × NCC, tô xanh giá thấp nhất từng dòng, khung NCC có tổng thấp nhất, % so với dự toán; chọn NCC kèm lý do (ghi nhật ký nếu không chọn giá thấp nhất) → tự sinh PO nháp theo giá đã báo |
| Đơn mua hàng (PO) | Lập từ RFQ, từ PR hoặc trực tiếp; chặn đặt hàng NCC chưa duyệt / danh sách đen; duyệt theo ngưỡng; gửi NCC; in đơn đặt hàng; hủy (khi chưa nhận hàng); cảnh báo trễ hạn; **điều chỉnh đơn đã gửi** (số lượng, giá, ngày giao, thêm mặt hàng; đổi giá cả khi đã nhận hàng / đã có hóa đơn, tự tính chênh lệch để ghi có hoặc xuất hóa đơn điều chỉnh; tăng nghĩa vụ thì Giám đốc duyệt lại, NCC xác nhận lại, lưu từng lần) và **đóng đơn giao thiếu** (`docs/VAN-HANH.md` mục 32) |
| Nhận hàng (GRN) | Nhận nhiều đợt, số lượng đạt / không đạt, không cho nhận vượt số đặt; tự cập nhật trạng thái PO (nhận một phần / đủ) và hoàn tất PR; in phiếu nhận; chọn kho nhập; ảnh hàng nhận chụp trên điện thoại (`docs/VAN-HANH.md` mục 39) |
| Kho nhiều điểm & kiểm kê | Nhiều kho mỗi pháp nhân, tồn theo kho (tổng luôn bằng tồn toàn công ty), chuyển kho, kiểm kê kiểm mù có quét mã vạch và Giám đốc duyệt chênh lệch rồi tự ghi điều chỉnh (`docs/VAN-HANH.md` mục 40) |
| Hủy phiếu nhận, trả đúng kho | Hủy phiếu nhập sai (giữ lại để tra cứu), phiếu trả hàng ghi kho xuất |
| Kiểm kê & thông báo đẩy trên điện thoại | Đếm mù bằng quét mã; đẩy thông báo qua Firebase của đơn vị (mặc định tắt); email NCC tiếng Việt hoặc Anh |
| Yêu cầu cấp phát, hàng sắp hết hạn | Phòng ban xin hàng trong kho, trưởng bộ phận duyệt, kho xuất theo phiếu; lô sắp hết hạn (ước tính FEFO) và nhắc tự động |
| Giá trị tồn & tiêu hao | Giá trị tồn bình quân gia quyền; báo cáo xuất kho / tiêu hao theo phòng ban |
| Điểm đặt theo kho, xuất theo lô | Kho thiếu hàng: gợi ý chuyển từ kho dư rồi mới mua; xuất và chuyển kho ghi đúng lô, bỏ qua lô hết hạn |
| Chữ ký số hóa đơn XML | Phát hiện hóa đơn bị sửa sau khi ký; đối chiếu chứng thư với CA tin cậy và MST người bán |
| Khóa sổ kho, kiểm kê theo lô | Khóa sổ theo tháng, chốt giá trị tồn; kiểm kê và trả hàng theo lô; đơn hàng ghi kho nhận; báo cáo tiếng Anh |
| Bút toán kho, GS1, ngoại tuyến | Bút toán xuất kho / kiểm kê theo giá vốn; cấp phát tính ngân sách (tùy chọn); quét GS1 lô / hạn dùng; báo cáo email và cổng NCC theo ngôn ngữ; điện thoại gửi lại khi có mạng |
| Phân công & chu kỳ mua sắm | Giao đề nghị đã duyệt cho người mua (tự theo nhóm hàng), tải việc, chuyển việc; báo cáo thời gian chu kỳ PR → PO → nhận hàng; thời gian giao thực tế của NCC trên bảng so sánh; cảnh báo ngày cần hàng quá gấp |
| Chào giá cuối, rủi ro NCC khi chọn | Mời chào giá cuối (BAFO) niêm phong trên cổng, ghi nhận tiết kiệm; rủi ro / xếp loại / giao đúng hạn trên bảng so sánh, NCC cần lưu ý trình Giám đốc; NCC tự gia hạn báo giá trên cổng |
| Giá đánh giá báo giá, hiệu lực báo giá | So sánh theo tổng chi phí (chi phí kèm theo, trả chậm, bảo hành thiếu); giá mua gần nhất và cảnh báo giá thấp / cao bất thường trên bảng so sánh; hiệu lực báo giá, chặn chọn báo giá hết hạn, gia hạn và nhắc việc |
| Kiểm tra trước khi mua, chi tiêu lẻ | Cảnh báo đề nghị trùng / PO chưa giao / tồn kho / hợp đồng khung khi lập và duyệt PR; giá mua gần nhất và cảnh báo PO cao giá; báo cáo chi tiêu lẻ và nhóm hàng nên gom |
| Chi phí mua hàng, tài sản, đọc hóa đơn | Phân bổ vận chuyển / bảo hiểm / thuế nhập khẩu vào giá vốn; sổ tài sản cố định và công cụ dụng cụ (ghi tăng từ phiếu nhận, bàn giao, khấu hao); hóa đơn XML thay thế / điều chỉnh; đọc hóa đơn PDF / ảnh bằng AI (tùy chọn) |
| Hóa đơn XML trên cổng, tồn kho chậm | NCC gửi tệp XML trên cổng (tự điền, kiểm chữ ký); kiểm tệp XML khi nhập tay; tra cứu thu hồi chứng thư (tùy chọn); báo cáo ABC / hàng chậm luân chuyển; ô kho trên bảng điều khiển |
| Email gửi nhà cung cấp | Thư mời báo giá, nhắc hạn, gia hạn / thu hồi / hủy, kết quả, đơn hàng mới / điều chỉnh / hủy; hàng đợi có nhật ký, thử lại, gửi lại (`docs/VAN-HANH.md` mục 36) |
| Báo cáo gửi email | Đăng ký báo cáo chuẩn gửi theo ngày / tuần / tháng tới email, dựng theo quyền và pháp nhân của người đăng ký, kèm Excel (`docs/VAN-HANH.md` mục 37) |
| Tìm kiếm toàn cục | Ô tìm ở menu: gợi ý chứng từ, NCC, hàng hóa theo số / tên / MST / mã vạch, đúng quyền xem; Enter mở thẳng chứng từ (`docs/VAN-HANH.md` mục 38) |
| Đánh giá NCC | 4 tiêu chí (chất lượng, tiến độ, giá, dịch vụ) sau khi nhận đủ → cập nhật điểm trung bình NCC |
| Người dùng | 6 vai trò: Người đề nghị, Trưởng bộ phận, Ban Giám đốc, Nhân viên mua hàng, Kế toán, Quản trị; gán phòng ban (theo danh mục) |
| Chỉ định thầu / Đấu thầu rộng rãi / Hợp đồng | Hồ sơ chào giá chỉ định (căn cứ, chứng minh, cảnh báo chia nhỏ gói), **gửi yêu cầu báo giá cho NCC qua cổng, báo giá niêm phong**; danh sách báo giá NCC / báo giá chào hàng cạnh tranh / đánh giá hồ sơ chào giá; gói thầu 1 túi / 2 túi, tổ chuyên gia, làm rõ – sửa đổi HSMT, kiến nghị; **đàm phán hợp đồng** theo thứ tự xếp hạng (giá trúng thầu = giá sau đàm phán, biên bản in được); **báo cáo thẩm định kết quả LCNT** bởi người thẩm định độc lập (ký xác nhận, bắt buộc thống nhất trước khi Giám đốc duyệt); danh sách theo bước: đánh giá HSDT/HSCG, đàm phán, báo cáo đánh giá, thẩm định; hợp đồng, hợp đồng khung đặt hàng nhiều đợt; xuất dữ liệu đăng tải gói thầu |
| Báo cáo | 10 báo cáo chuẩn (chi tiêu, hình thức, tiến độ PR, giao hàng, NCC, cạnh tranh, hợp đồng, ngân sách, phân tích giá, cảnh báo rủi ro) – lọc, in, Excel; báo cáo động xuất SQL / thiết kế |

### Tính năng theo lộ trình mở rộng

| Giai đoạn | Tính năng |
|---|---|
| 1. Vận hành | **Thông báo** trong hệ thống + email (SMTP), nhắc hạn tự động · **Ngân sách** phòng ban × nhóm hàng × năm, kiểm soát khi gửi / duyệt PR · **Hạn mức duyệt** theo phòng ban, **ủy quyền** duyệt khi vắng mặt |
| 2. Cổng NCC (`/PortalAccount/Login`) | Menu: hướng dẫn nộp thầu · quản lý đơn đặt hàng (tìm, lọc trạng thái theo góc nhìn NCC, xem nhanh từng đơn) · quản lý gói thầu · **quản lý chào giá** (chào giá cạnh tranh + chỉ định) · thông báo mời thầu / mời sơ tuyển / kết quả (xem không cần đăng nhập) · đăng ký sơ tuyển · NCC tự đăng ký, hồ sơ pháp lý (xác minh, cảnh báo hết hạn) · **báo giá / HSDT online niêm phong** (mã hóa đến khi mở, biên nhận SHA-256 in được, lịch sử các lần nộp) · dự thầu: tải file HSMT, gửi đề nghị làm rõ, cảnh báo HSMT sửa đổi sau khi đã nộp, đếm ngược đóng thầu, HSDT nhiều thành phần (kỹ thuật / tài chính – gói hai túi chỉ mở file tài chính khi mở hồ sơ tài chính / bảo đảm / năng lực) có tự tính giá và kiểm tra bảo đảm dự thầu, hiệu lực HSDT trước khi nộp · biên bản mở thầu, kết quả đánh giá của mình, thông báo kết quả, kiến nghị online · xác nhận PO, báo giao hàng, gửi hóa đơn · khóa tài khoản khi sai mật khẩu nhiều lần |
| 3. Mua hàng → thanh toán | **Hóa đơn & đối chiếu 3 bên** PO – phiếu nhận – hóa đơn · đề nghị thanh toán (phạt chậm giao, khấu trừ tạm ứng) · hợp đồng nâng cao (phụ lục, lịch thanh toán, bảo lãnh) · **REST API** `/api/v1` cho ERP (API key) |
| 4. Tối ưu & tuân thủ | **Kế hoạch mua sắm năm** + gom nhu cầu · **mua theo hợp đồng khung** (catalog) · phân tích giá & cảnh báo rủi ro · **ký xác nhận** quyết định phê duyệt (mật khẩu + mã băm nội dung) · giao diện điện thoại, cài như ứng dụng |
| 5. Kiểm soát gian lận | **Đổi tài khoản ngân hàng NCC có xác minh** (menu Nguồn cung → Đổi tài khoản NCC): NCC gửi đề nghị trên cổng kèm giấy xác nhận ngân hàng (hoặc nhân viên lập hộ) → bộ phận mua hàng *gọi lại số điện thoại có sẵn trong hồ sơ* và ghi kết quả → Giám đốc / Kế toán phê duyệt (khác người đề nghị và người xác minh); cảnh báo tài khoản trùng NCC khác; sau khi đổi, khoản chi bị tạm giữ `BankChangeHoldDays` ngày trong file chi ngân hàng; form NCC và cổng NCC không còn sửa trực tiếp số tài khoản · **Sổ khai báo quan hệ lợi ích** (Danh mục → Khai báo lợi ích): nhân sự khai báo quan hệ (người thân, cổ phần, làm việc, lợi ích tài chính) với NCC; người có khai báo không duyệt PO / chỉ định / kết quả thầu / thanh toán / chọn NCC (RFQ, đấu giá) của NCC đó, thành viên tổ chuyên gia khai báo theo từng nhà thầu khi cam kết và tự động bị loại khỏi phiếu chấm HSDT đó (kết quả đánh giá chỉ đòi điểm của các thành viên không xung đột, Giám đốc được báo) · **Phân tách nhiệm vụ (SoD)** (Báo cáo → Phân tách nhiệm vụ): 6 quy tắc lập PO / duyệt PO / nhận hàng / ghi hóa đơn / đề nghị – duyệt – chi thanh toán, mỗi quy tắc Tắt / Cảnh báo / Chặn, báo cáo vi phạm quá khứ xuất Excel · **Phát hiện bất thường** (Báo cáo → Phát hiện bất thường): chia nhỏ PO dưới ngưỡng duyệt, PO dồn sát ngưỡng, NCC dùng chung điện thoại / email / tài khoản / địa chỉ, giá chào giống hệt hoặc sát nhau, tập trung một NCC, NCC mới tạo nhận đơn lớn; kết quả rà soát ghi nhận (không vi phạm / có vi phạm) và thông báo định kỳ cho dấu hiệu nghiêm trọng mới · quyết định đổi tài khoản NCC phải ký bằng mật khẩu · khai báo lợi ích còn chặn duyệt hợp đồng, phụ lục, quyết toán, điều chỉnh giá, hóa đơn, sơ tuyển |
| 6. Sau nhận hàng | **Trả hàng cho NCC** (menu Giao nhận hàng → Trả hàng cho NCC, hoặc nút Trả hàng ở PO): phiếu nháp → gửi trả → NCC xác nhận đã nhận lại; khi xác nhận, số đã nhận đạt của PO giảm và PO mở lại để giao bù · **Hóa đơn ghi có** (Hóa đơn → Hóa đơn ghi có): ghi nhận hóa đơn điều chỉnh giảm của NCC (trả hàng, điều chỉnh giá, chiết khấu), kế toán khác người ghi nhận xác nhận, sau đó tự trừ vào đề nghị thanh toán hóa đơn kế tiếp của NCC (hoàn lại nếu đề nghị bị từ chối) · **dung sai đối chiếu 3 bên** theo % (`MatchQtyTolerancePercent`, `MatchPriceTolerancePercent`, mặc định 0) |
| 7–8. Kiểm tra chất lượng và khiếu nại | **Kiểm tra chất lượng đầu vào** (lô / hạn dùng / serial / bảo hành trên phiếu nhận, ảnh minh chứng, điểm rủi ro NCC) và **Khiếu nại NCC & bảo hành**: hạn phản hồi theo mức độ, NCC gửi CAPA qua cổng, theo dõi bảo hành, cảnh báo quá hạn. |
| 9. Kế toán cuối kỳ | **GRNI** (Báo cáo → Hàng nhận chưa có hóa đơn): dự phòng hàng đã nhận chưa có hóa đơn kèm tuổi nợ · **chuyển ngân sách có duyệt** và cam kết thanh toán hợp đồng theo năm · **khấu trừ thuế nhà thầu nước ngoài / TNCN** khi duyệt thanh toán (tỷ lệ cấu hình, mặc định chỉ tham khảo). |
| 10. Cộng tác & SLA | **bình luận @nhắc tên**, theo dõi chứng từ, bộ lọc lưu sẵn · **việc cần làm theo vai trò** ở trang chủ và thống kê **SLA** thời gian chờ duyệt (trung vị / P90, chứng từ quá hạn) · **nghiệm thu dịch vụ** theo hợp đồng, có thể bắt buộc trước khi đề nghị thanh toán đợt. |
| 11. Dữ liệu cá nhân & chữ ký số | **Nghị định 13**: sổ hoạt động xử lý, sự đồng ý, yêu cầu của chủ thể và sự cố (hạn 72 giờ), ẩn danh theo yêu cầu xóa · **chữ ký số CA** (CMS / PKCS#7 tách rời, CA tin cậy cấu hình được, tương thích OpenSSL, không tra cứu CRL / OCSP) · xuất gói dữ liệu gói thầu JSON / XML (định dạng nội bộ, chưa phải đặc tả chính thức). |
| 12. Dòng tiền, Kraljic & RFx | **dòng tiền chi** theo tuần và **chiết khấu thanh toán sớm** (lợi suất quy năm so với chi phí vốn; trừ vào số thực chi khi lập đề nghị, chặn chi quá hạn hưởng, bỏ chiết khấu khi không kịp) · **ma trận Kraljic** nhóm hàng (tác động chi tiêu × rủi ro nguồn cung, điều chỉnh kèm lý do) · **mẫu RFx** (RFI / RFQ / RFP, câu hỏi theo phần, trọng số, chèn vào RFQ / gói thầu). |
| 13. Đưa vào vận hành | **nhập Excel hàng loạt** (15 loại: NCC, hàng hóa, tồn kho, ngân sách, hợp đồng kèm phạt / thu hồi tạm ứng / bảo đảm, mốc thanh toán, bảo lãnh, điều khoản phạt, công thức và kỳ điều chỉnh giá, nghĩa vụ, KPI và kết quả đo, nghiệm thu dịch vụ, đơn hàng đang mở; kiểm tra từng dòng trước khi ghi) · **phân trang phía máy chủ** 20 danh sách + xuất toàn bộ kết quả lọc · **bàn giao công việc** khi nhân sự thay đổi, khóa tài khoản ngắt phiên · **mật khẩu**: chính sách, hết hạn, buộc đổi, Mua hàng đặt lại mật khẩu NCC · **xuất bút toán kế toán** theo đợt · **công nợ & thanh toán** trên cổng NCC · **Từ viết tắt & quy trình** (58 thuật ngữ, quản trị tự chỉnh, lịch sử thay đổi) · **kiểm thử trình duyệt** (`tests/e2e`, cả trong CI) và đo hiệu năng (`scripts/perf-seed.sql`) |

Trang quản trị: Danh mục dùng chung, Hạn mức & ủy quyền, Tích hợp ERP (API key + tài liệu endpoint), Dữ liệu mẫu (nạp / gỡ bộ dữ liệu 15 tháng; "Nạp bổ sung luồng mở rộng" thêm sơ tuyển, ngân hàng giá, bảng giá tiêu chuẩn, kế hoạch năm, đàm phán / thẩm định LCNT, hỏi đáp HSMT, cổng NCC mẫu ncc1–4@ncc-mau.vn, hồ sơ pháp lý NCC, cơ cấu khối, nhóm hàng 2 cấp, quyền theo gói, biểu mẫu Word, **và bộ dữ liệu xây dựng theo BOQ** `MAU-…-XD-`: gói nháp đang lập BOQ 15 dòng có cơ cấu giá / chi phí chung, lợi nhuận, dự phòng và 2 phiên bản để so sánh; gói đấu thầu theo BOQ với 3 nhà thầu chào giá từng dòng – có cảnh báo giá thấp / cao bất thường –, hợp đồng thi công, tạm ứng, phụ lục khối lượng phát sinh PL01, 3 đợt nghiệm thu khối lượng (đã chi / chờ duyệt thanh toán / nháp)). **Kịch bản nghiệp vụ** (menu người dùng): 8 luồng theo bước, mỗi bước có tài khoản nên dùng và link tới chứng từ đang ở đúng bước.

Ngưỡng duyệt cấu hình trong `appsettings.json`:

```json
"Procurement": {
  "PrDirectorThreshold": 50000000,   // PR vượt mức này cần thêm Giám đốc duyệt
  "PoApprovalThreshold": 100000000,  // PO vượt mức này cần Giám đốc duyệt trước khi gửi NCC
  "MinVendorsPerRfq": 3,             // số NCC tối thiểu mời báo giá
  "MinValidQuotes": 3,               // số báo giá hợp lệ tối thiểu; ít hơn → kết quả RFQ phải trình Giám đốc duyệt
  "DefaultDeliveryAddress": "Kho công ty – Tầng 1, tòa nhà văn phòng",
  "CompetitiveQuotationMax": 5000000000,   // dự toán ≤ mức này gợi ý Chào hàng cạnh tranh, vượt → Đấu thầu rộng rãi
  "DirectPurchaseMonths": 12,              // Mua sắm trực tiếp: PO tham chiếu đặt trong vòng N tháng
  "DirectPurchaseMaxQuantityPercent": 130, // Mua sắm trực tiếp: tổng khối lượng ≤ % khối lượng PO tham chiếu
  "DirectAwardMax": 100000000,             // Chỉ định thầu: giá trị sau thương thảo tối đa (vượt chỉ khi khẩn cấp)
  "DirectAwardSplitWindowDays": 90,        // Chỉ định thầu: cộng dồn tờ trình cùng NCC / nhóm hàng trong N ngày để cảnh báo chia nhỏ gói
  "MaxAttachmentMb": 10,                   // Dung lượng tối đa mỗi file đính kèm
  "TenderMinBiddingDays": 10,              // Đấu thầu: từ phát hành HSMT đến đóng thầu tối thiểu N ngày
  "TenderAmendmentMinDays": 3,             // Đấu thầu: sửa đổi HSMT sát hạn hơn N ngày thì bắt buộc gia hạn đóng thầu
  "TenderQuestionMinDays": 3,              // Đấu thầu: nhà thầu gửi đề nghị làm rõ HSMT qua cổng chậm nhất N ngày trước đóng thầu
  "TenderAppraisalRequired": true,         // Đấu thầu: bắt buộc báo cáo thẩm định (thống nhất) trước khi Giám đốc phê duyệt kết quả LCNT
  "StandardPriceCeilingPercent": 10,       // Bảng giá tiêu chuẩn: giá trần mặc định = giá tiêu chuẩn + N%
  "TenderMinCommittee": 3,                 // Đấu thầu: số thành viên tổ chuyên gia tối thiểu
  "TenderComplaintDays": 5,                // Đấu thầu: thời gian nhà thầu kiến nghị kết quả trước khi ký hợp đồng
  "BankChangeHoldDays": 3,                 // Sau khi đổi tài khoản NCC, tạm giữ chi N ngày (0 = không giữ)
  "BudgetControl": "Warn",                 // Off / Warn (duyệt vượt phải ghi lý do) / Block (chặn)
  "BudgetWarnPercent": 90,                 // cảnh báo khi ngân sách đã dùng từ mức này
  "RequireSignature": true                 // quyết định duyệt / từ chối phải nhập lại mật khẩu (ký xác nhận)
},
"Notifications": {
  "IntervalMinutes": 30,                   // chu kỳ quét nhắc hạn + gửi email
  "StaleApprovalDays": 2, "ExpiryWarningDays": 30,
  "BaseUrl": "http://localhost:8110",      // link trong email
  "Email": { "Enabled": false, "Host": "", "Port": 587, "EnableSsl": true, "UserName": "", "Password": "", "From": "eprocurement@company.local" }
}
```
Hạn mức duyệt theo phòng ban (ghi đè `PrDirectorThreshold` / `PoApprovalThreshold`) cấu hình trên trang **Hạn mức & ủy quyền**.
Trong Docker: `Procurement__PoApprovalThreshold: "200000000"` trong phần `environment`.

## 2. Cấu trúc (MVC)

```
EProcurement.sln
src/EProcurement.Web/
├── Controllers/  Account, Home, Approvals, PurchaseRequests, Items, Vendors, Rfqs,
│                 PurchaseOrders, GoodsReceipts, Users  (+ ProcControllerBase)
├── Models/Entities/  AppUser, Category, Item, Vendor, VendorCategory, PurchaseRequest(+Line),
│                     Rfq, RfqLine, RfqVendor, VendorQuoteLine, PurchaseOrder(+Line),
│                     GoodsReceipt(+Line), VendorEvaluation, ApprovalHistory
├── ViewModels/  Data/ (EProcDbContext, DbSeeder, DocNumbers)  Infrastructure/ (ProcurementSettings, helpers)
├── Views/       Razor + Bootstrap 5; _LineEditor dùng chung cho PR/RFQ/PO; _History nhật ký duyệt
└── wwwroot/js/site.js   bộ soạn dòng chứng từ (thêm/xóa dòng, chọn hàng, tính tiền)
Dockerfile, docker-compose.yml (PA A), docker-compose.shared-db.yml (PA B)
deploy-eproc-shared-db.ps1 + run-eproc-B.cmd
```

Số chứng từ tự sinh: `PR-2026-0001`, `RFQ-…`, `PO-…`, `GRN-…`. Mọi thao tác duyệt / từ chối / gửi / nhận được ghi vào `ApprovalHistories`.

## 3. Chạy

**Visual Studio / dotnet** (cần .NET 10 SDK – `global.json` chốt SDK 10.0.x): sửa `ConnectionStrings:EProcConnection` trong `appsettings.json` → `cd src/EProcurement.Web && dotnet run`. Lần đầu tự tạo database `EPROC_DB` + dữ liệu mẫu (7 người dùng, 6 nhóm hàng, 14 mặt hàng, 8 NCC, 7 PR ở đủ trạng thái, 2 RFQ, 6 PO, 5 phiếu nhận hàng).

**Docker – dùng chung SQL Server (giống HRM, CRM):** double-click `run-eproc-B.cmd`. Script tự tìm SQL Server đang chạy, tạo login riêng `eproc_app`, chọn port trống từ 8110, build & chạy `eproc-web`.

**Docker – SQL Server riêng:** `copy .env.example .env` → `docker compose up -d --build` → `http://localhost:8110` (SQL: `localhost,1436`).

| Tài khoản (mật khẩu `Abc@123`) | Vai trò | Phòng ban |
|---|---|---|
| admin | Quản trị hệ thống | Phòng CNTT |
| director | Ban Giám đốc | Ban Giám đốc |
| approver | Trưởng bộ phận | Phòng CNTT |
| approver2 | Trưởng bộ phận | Phòng Hành chính |
| requester | Người đề nghị | Phòng CNTT |
| requester2 | Người đề nghị | Phòng Hành chính |
| buyer | Nhân viên mua hàng | Phòng Mua hàng |

**Kịch bản demo:** `requester` tạo PR laptop (> 50 triệu) → `approver` duyệt ở "Chờ tôi duyệt" → `director` duyệt → `buyer` mở PR → Lập RFQ → Nhập báo giá 3 NCC → So sánh báo giá → Chọn NCC → PO → Duyệt / Gửi NCC → Nhận hàng → Đánh giá NCC.

## 4. Ghi chú kỹ thuật

- Lược đồ CSDL quản lý bằng EF Core migration (`src/EProcurement.Web/Data/Migrations`), ứng dụng tự áp migration còn thiếu khi khởi động; xem `docs/VAN-HANH.md` mục 1.
- Tắt dữ liệu mẫu: `Database__SeedOnStartup=false`.
- Khóa ngoại `ON DELETE NO ACTION` — chứng từ không xóa, chỉ hủy.
- Tên trùng với HRM/CRM được tách: project `eproc`, container `eproc-web` / `eproc-sqlserver`, DB `EPROC_DB`, port 8110 / 1436.

- Báo giá / HSDT online được mã hóa bằng ASP.NET Data Protection; khóa lưu ở volume `/app/keys` (`DataProtection__KeysPath`) – **phải sao lưu volume này**, mất khóa thì không mở được hồ sơ đang niêm phong.
- REST API: header `X-Api-Key`, tối đa 120 request / phút / key; tài liệu trên trang Tích hợp ERP.

## 5. Kiểm thử

```
dotnet test tests/EProcurement.Tests
```
Test đơn vị cho quy tắc nghiệp vụ và phân quyền (hơn 900 test; không cài .NET 10 SDK thì chạy `bash scripts/test-docker.sh`). Kiểm thử trình duyệt: `tests/e2e` (`bash tests/e2e/run.sh`). Ứng dụng điện thoại: `flutter test` trong `mobile/`.

## 6. Việc còn lại

- Ký số từ xa / USB token ký thẳng trên hệ thống (hiện người dùng ký ngoài rồi tải tệp chữ ký CMS / PKCS#7 lên để xác minh).
- Kết nối trực tiếp Hệ thống mạng đấu thầu quốc gia (hiện xuất file dữ liệu đăng tải).
- Ứng dụng điện thoại: bản iPhone, thông báo đẩy Firebase, thử giải mã mã vạch trên điện thoại thật.
