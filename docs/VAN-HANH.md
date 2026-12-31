# Vận hành E-Procurement

Tài liệu cho người triển khai / quản trị hệ thống. Phạm vi: nâng cấp CSDL, sao lưu – phục hồi, giám sát, bảo mật đăng nhập.

## 1. Thay đổi cơ sở dữ liệu (migration)

Lược đồ CSDL quản lý bằng **EF Core migration** (`src/EProcurement.Web/Data/Migrations`). Ứng dụng tự áp migration còn thiếu khi khởi động.

| Tình huống khi khởi động | Hành vi |
|---|---|
| CSDL chưa có | Tạo mới đủ bảng bằng migration, nạp dữ liệu nền |
| CSDL tạo **trước** khi có migration (CSDL cũ) | Tự sao lưu → nâng cấp lần cuối bằng cơ chế SQL cũ → ghi mốc `Baseline` → áp migration mới |
| CSDL đã theo migration, còn migration chờ | Tự sao lưu → áp migration |

**Quy tắc cho lập trình viên:** mọi bảng / cột mới tạo bằng migration, **không** thêm vào `DbSeeder.UpgradeSchemaAsync` (cơ chế cũ đã đóng băng).

```powershell
dotnet tool restore                                   # lần đầu (công cụ dotnet-ef nằm trong dotnet-tools.json)
dotnet restore src/EProcurement.Web                   # dotnet-ef 10 cần dự án đã restore (cần .NET 10 SDK)
dotnet tool run dotnet-ef migrations add TenMigration --project src/EProcurement.Web --output-dir Data/Migrations
dotnet tool run dotnet-ef migrations script --idempotent --project src/EProcurement.Web   # xem / xuất script SQL để DBA rà soát
```

Cấu hình (`appsettings` hoặc biến môi trường `Database__...`):

| Khóa | Mặc định | Ý nghĩa |
|---|---|---|
| `Database:BackupBeforeMigrate` | `true` | Sao lưu trước khi nâng cấp CSDL đang có dữ liệu |
| `Database:RequireBackupBeforeMigrate` | `false` (compose: `true`) | `true`: không nâng cấp nếu sao lưu thất bại |
| `Database:BackupPath` | `/var/opt/mssql/backup` | Thư mục **trên máy chủ SQL Server** |
| `Database:AutoBackup` | `false` (compose: `true`) | Sao lưu hằng ngày sau `AutoBackupHour` (mặc định 2h) |
| `Database:AutoDrill` | `true` | Chủ nhật: tự diễn tập phục hồi sau khi sao lưu |

## 2. Sao lưu và phục hồi

- **Tự động:** mỗi ngày một bản, tên theo thứ (`EPROC_DB_daily_Monday.bak`…) → luôn có 7 bản cuốn chiếu, không cần dọn.
- **Thủ công / xem lịch sử / diễn tập:** *Thiết lập › Sao lưu & phục hồi* (chỉ Quản trị).
- **Diễn tập phục hồi:** phục hồi bản sao lưu vào CSDL tạm `EPROC_DB_DRILL`, đối chiếu số dòng 13 bảng chính với lúc sao lưu, xóa CSDL tạm. Không đụng dữ liệu đang chạy. Thất bại → thông báo Quản trị và `/health/ready` báo *Degraded*.
- **Bản sao ngoài máy chủ (bắt buộc cho sản xuất):** tệp trên volume `eproc-backup` cùng máy với CSDL nên **không** thay thế sao lưu ngoài.

```powershell
.\scripts\backup.ps1 -Dest D:\Backups\eproc -KeepDays 30           # sao lưu + chép ra ngoài + SHA256 + dọn bản cũ
.\scripts\restore.ps1 -File D:\Backups\eproc\EPROC_DB_offsite_....bak            # phục hồi vào CSDL kiểm tra EPROC_DB_RESTORETEST
.\scripts\restore.ps1 -File D:\Backups\eproc\EPROC_DB_offsite_....bak -Live -Force   # PHỤC HỒI ĐÈ CSDL ĐANG CHẠY (mất dữ liệu sau bản sao lưu)
```

Khuyến nghị: lên lịch `backup.ps1` bằng Windows Task Scheduler mỗi đêm; lưu sang ổ / máy khác; kiểm tra trang *Sao lưu & phục hồi* hằng tuần.

## 3. Giám sát

| Điểm | Dùng để |
|---|---|
| `GET /health/live` | Tiến trình còn sống (Docker healthcheck, load balancer) |
| `GET /health/ready` | CSDL kết nối được, không còn migration chờ, sao lưu ≤ 36 giờ, diễn tập gần nhất đạt. `Unhealthy` = 503, `Degraded` = 200 kèm cảnh báo |
| Log JSON (`Logging__Json=true`) | Mỗi dòng một sự kiện; có `CorrelationId`. Cảnh báo yêu cầu chậm (`Logging:SlowRequestMs`, mặc định 3000 ms) và 5xx |
| Header `X-Correlation-Id` | Cùng mã với trang lỗi và cột *CorrelationId* của nhật ký thay đổi – tra một sự cố xuyên suốt |

Gợi ý: cho công cụ giám sát (Uptime Kuma, Zabbix, Prometheus blackbox…) gọi `/health/ready` mỗi phút.

## 4. Bảo mật đăng nhập

**Xác thực hai lớp (TOTP)** – người dùng bật tại *menu người dùng › Bảo mật tài khoản* (quét QR bằng Google / Microsoft Authenticator…, có 10 mã khôi phục). Quản trị bắt buộc theo vai trò tại *Thiết lập › Bảo mật đăng nhập*; khuyến nghị tối thiểu cho Quản trị, Giám đốc, Kế toán. Mất điện thoại và mã khôi phục: Quản trị bấm *Đặt lại 2FA* trong màn hình sửa người dùng. Cổng nhà cung cấp chưa áp dụng 2FA.

**Đăng nhập một lần (SSO, OpenID Connect)** – tắt mặc định. Bật bằng cấu hình:

```json
"Sso": {
  "Enabled": true,
  "Authority": "https://login.microsoftonline.com/<tenant-id>/v2.0",
  "ClientId": "<application-id>", "ClientSecret": "<secret>",
  "AllowLocalLogin": true, "TrustIdpMfa": true,
  "AutoProvision": false, "AllowedDomains": ["congty.vn"]
}
```

Đăng ký ứng dụng ở nhà cung cấp danh tính với **Redirect URI** `https://<tên-miền>/signin-oidc`. Người dùng được khớp theo **email** với tài khoản đã có trong hệ thống (không tự cấp quyền; `AutoProvision` chỉ tạo tài khoản vai trò thấp, không bao giờ Quản trị / Giám đốc). `AllowLocalLogin=false` ẩn form mật khẩu, chỉ tài khoản Quản trị còn đăng nhập mật khẩu được (qua `/Account/Login?local=1`) khi SSO sự cố. **Chưa kiểm thử đăng nhập trọn vẹn với nhà cung cấp danh tính thật** (đã kiểm tra nút, chuyển hướng, PKCE, khớp tài khoản bằng test) – xem biên bản nghiệm thu mục F.

**Nhật ký thay đổi dữ liệu** – *Báo cáo › Nhật ký thay đổi dữ liệu* (Quản trị, Giám đốc): từng trường đổi, giá trị cũ / mới, người thực hiện, lọc, xuất CSV. Trường nhạy cảm (mật khẩu, khóa 2FA) chỉ ghi "đã thay đổi". Bảng tăng dần theo thời gian – cần chính sách lưu / lưu trữ nhật ký theo quy định của tổ chức.

**Kiểm soát ghi đồng thời** – hai người cùng sửa một chứng từ: người lưu sau nhận thông báo và quay lại form với dữ liệu mới nhất, không ghi đè. Áp dụng cho 21 loại chứng từ chính (PR, PO, gói, gói thầu, hợp đồng, thanh toán, hóa đơn…); form sửa của PR, PO, gói thầu, gói mua sắm, chỉ định thầu, KHLCNT, NCC, hàng hóa mang sẵn khóa phiên bản, các thao tác duyệt / chuyển trạng thái được bảo vệ tự động.

## 5. Biến môi trường Docker (tóm tắt)

`EPROC_SA_PASSWORD` (trong `.env`, không commit) · `EPROC_WEB_PORT` · `Database__*` · `Sso__*` · `Logging__Json` · `DataProtection__KeysPath` (volume `eproc-keys` – mất volume này thì mọi phiên đăng nhập và bí mật 2FA không giải mã được: **sao lưu volume khóa cùng CSDL**).

## 6. Nhóm tính năng giá trị kinh doanh (ưu tiên B)

| Mục | Màn hình | Ghi chú vận hành |
|---|---|---|
| Theo dõi tiết kiệm | Báo cáo → Theo dõi tiết kiệm | Tự đồng bộ từ gói đã chọn nhà thầu; Kế toán xác nhận đường cơ sở; khoản chuyển "đã thực hiện" khi gói hoàn tất. Chỉ tiêu năm lưu trong cấu hình `savings`. |
| Phân tích chi tiêu | Báo cáo → Phân tích chi tiêu | Đọc từ PO đã duyệt trở lên; không ghi dữ liệu. HHI, ABC, đuôi chi tiêu, chi ngoài hợp đồng. |
| Điều khoản, nghĩa vụ, KPI, gia hạn | Hợp đồng → Quản lý (Điều khoản, nghĩa vụ & KPI), Sổ gia hạn, Thư viện điều khoản | Hai cảnh báo mới trong Thiết lập → Cảnh báo: `contract-renewal`, `obligation-due`. Thư viện 12 điều khoản chuẩn được nạp tự động khi chưa có. |
| Đa tiền tệ | Thiết lập → Tỷ giá ngoại tệ | Giá trị hợp đồng luôn VND; ngoại tệ chỉ để theo dõi vị thế. Hóa đơn XML chỉ nhận VND. |
| Hóa đơn điện tử XML | Hóa đơn → Nhập hóa đơn từ XML | Đọc cấu trúc HDon/DLHDon; kiểm tra MST (độ dài + chữ số kiểm tra), trùng hóa đơn, đối chiếu 3 bên. **Chữ ký số KHÔNG được xác thực** – tra cứu trên cổng cơ quan thuế. |
| Chi theo lô | Thanh toán → Chi theo lô | Xuất CSV/Excel cho ngân hàng điện tử (nội dung không dấu ≤ 140 ký tự); không kết nối trực tiếp ngân hàng. Ghi nhận đã chi theo lô dùng cùng logic ghi nhận chi từng đề nghị. |
| Webhook gửi ra | Thiết lập → Webhook tích hợp (Admin) | POST JSON ký HMAC-SHA256 (`X-EProc-Signature`, `X-EProc-Timestamp`, `X-EProc-Event`); thử lại 1/5/15/60/240 phút; 10 lần lỗi liên tiếp tự tạm ngưng. Chỉ https; chặn địa chỉ nội bộ (cả khi tên miền phân giải ra IP nội bộ). Khóa ký mã hóa bằng Data Protection, chỉ hiển thị một lần. |

Cấu hình: `Webhooks__Enabled` (mặc định true), `Webhooks__AllowPrivateNetworks` (mặc định false – chỉ bật khi thử nghiệm với receiver nội bộ / http).

Sao lưu: migration `BusinessValue` thêm 9 bảng; hệ thống tự sao lưu trước khi áp (mục 1). Dữ liệu mẫu cho nhóm này nạp cùng "Dữ liệu mẫu" (tỷ giá, điều khoản / nghĩa vụ / KPI, tiết kiệm đã xác nhận, một hợp đồng USD).

## 7. Nguồn cung nâng cao (ưu tiên C)

| Mục | Màn hình | Ghi chú vận hành |
|---|---|---|
| Đấu giá ngược | Lựa chọn NCC → Nguồn cung nâng cao → Đấu giá ngược; cổng NCC → Đấu giá ngược | NCC chỉ thấy hạng và giá của mình (và giá tốt nhất nếu phiên cho phép), không thấy tên đối thủ. Giờ đóng tính theo đồng hồ máy chủ; phiên tự gia hạn khi có giá chào trong N phút cuối (tối đa M lần). Phiên quá giờ tự chuyển "đã kết thúc" khi có người mở trang (không cần tiến trình nền). Chọn NCC trúng ghi nhận tiết kiệm = giá khởi điểm − giá trúng vào Theo dõi tiết kiệm. Chỉ đấu giá trên **tổng giá** cho phạm vi cố định; chưa hỗ trợ đấu giá theo từng dòng hàng. |
| RFI / RFP | Lựa chọn NCC → Nguồn cung nâng cao → RFI / RFP; cổng NCC → RFI / RFP | Bộ câu hỏi có trọng số; NCC sửa được phản hồi đến hạn (sửa nội dung thì điểm cũ bị xóa, phải chấm lại). Điểm tổng 0–100 = Σ trọng số × điểm/10. Danh sách rút gọn chuyển thành RFQ nháp (một dòng giữ chỗ – người mua bổ sung dòng hàng). |
| Rủi ro NCC liên tục | Nguồn cung → Rủi ro nhà cung cấp; cổng NCC → Chỉ tiêu tài chính | Điểm 0–100 từ: trạng thái, hồ sơ pháp lý, đánh giá hiệu quả, giao hàng trễ 12 tháng, mức phụ thuộc, tài chính **đã xác minh**. Mức: <20 thấp, <40 trung bình, <65 cao, còn lại nghiêm trọng; danh sách đen = 100. Chấm lại mỗi lần quét cảnh báo (cảnh báo `vendor-risk` trong Thiết lập → Cảnh báo) và khi bấm "Chấm lại ngay"; lưu ảnh chụp khi điểm đổi hoặc quá 7 ngày. Chỉ tiêu tài chính do NCC tự kê khai – chỉ tính vào điểm sau khi bộ phận mua hàng / kế toán xác minh với báo cáo tài chính. Điểm là công cụ hỗ trợ, **không thay quyết định** đưa NCC vào danh sách đen. |

## 8. Tồn kho, dự báo nhu cầu và kênh thông báo ngoài (ưu tiên D)

| Mục | Màn hình | Ghi chú vận hành |
|---|---|---|
| Tồn kho & đặt hàng lại | Nguồn cung → Tồn kho & đặt hàng lại | **Một kho chung**, chỉ cho mặt hàng được bật theo dõi. Tồn = tồn đầu kỳ + nhập (số lượng đạt trên phiếu nhận hàng kể từ ngày bắt đầu theo dõi, lấy tự động – không nhập tay) − xuất kho ± điều chỉnh kiểm kê. Cần đặt khi (tồn + PO đang về) ≤ điểm đặt hàng lại; tồn ≤ tồn an toàn là nghiêm trọng. Nút "Lập đề nghị mua bổ sung" tạo PR nháp. Không có kho nhiều điểm, lô / hạn dùng hay giá vốn. Cảnh báo `stock-reorder` (Thiết lập → Cảnh báo) báo bộ phận mua hàng mỗi tuần một lần cho mỗi mặt hàng. |
| Dự báo nhu cầu | Tồn kho → Dự báo nhu cầu | Chuỗi tháng từ xuất kho (nếu ≥ 4 tháng có dữ liệu) hoặc từ số lượng trên PO đã duyệt. Thử bình quân trượt, san bằng mũ, Holt; chọn sai số kiểm chứng ngược thấp nhất. Điểm đặt lại đề xuất = nhu cầu trong thời gian giao hàng + tồn an toàn (mức phục vụ ~95%). **Không tính mùa vụ, khuyến mại hay kế hoạch dự án** – xem là tham khảo, người dùng bấm "Áp dụng" mới đổi chính sách. |
| Teams / Zalo | Thiết lập → Kênh thông báo ngoài (Admin) | Đẩy thông báo "Cần xử lý" và "Cảnh báo" (tùy chọn thêm "Nhắc hạn") mỗi ~30 giây. Teams: một thẻ Adaptive Card vào kênh qua Workflows / Incoming Webhook; địa chỉ phải thuộc tên miền Microsoft. Zalo OA: tin riêng cho từng người đã gắn Zalo user id. Địa chỉ webhook và token mã hóa bằng Data Protection. Lần đầu bật chỉ gửi thông báo mới, không gửi lại lịch sử. **Token Zalo OA hết hạn nhanh và phải cấp lại thủ công**; Zalo chỉ cho nhắn người đã tương tác với OA trong 48 giờ. Gửi lỗi được ghi nhật ký, không tự thử lại. |

Cấu hình: `Channels__Enabled` (mặc định true), `Channels__AllowAnyHost` (mặc định false – chỉ bật khi thử với máy chủ nhận nội bộ). Migration `InventoryAndChannels` thêm 3 bảng (tự sao lưu trước khi áp). Dữ liệu mẫu: 6 mặt hàng có chính sách tồn kho (một dưới tồn an toàn, một tới điểm đặt lại) và xuất kho 8 tháng để dự báo.

Migration `AdvancedSourcing` thêm 9 bảng (tự sao lưu trước khi áp). Dữ liệu mẫu: 2 phiên đấu giá, 1 RFI, 1 RFP đã chấm điểm, chỉ tiêu tài chính 4 NCC (một NCC yếu) và lịch sử điểm rủi ro.

## 9. Thư viện văn bản pháp lý

Danh mục → Thư viện văn bản pháp lý: mọi người dùng nội bộ tra cứu (theo số hiệu, trích yếu, nội dung điều khoản, loại, tình trạng, lĩnh vực); bộ phận mua hàng thêm / sửa văn bản, điều khoản trích dẫn, tệp đính kèm (tối đa 20 MB) và quan hệ giữa văn bản (thay thế, sửa đổi, hướng dẫn).
- **Không tự đồng bộ với cổng văn bản của Nhà nước.** Tình trạng hiệu lực do người dùng cập nhật; văn bản quá ngày hết hiệu lực mà vẫn "Còn hiệu lực" bị cảnh báo đỏ.
- Mỗi văn bản có dấu "đã đối chiếu nguồn" (ai, khi nào). **Sửa nội dung văn bản hoặc thêm điều khoản sẽ xóa dấu này.**
- **Cơ quan ban hành** chọn từ danh mục "Cơ quan ban hành văn bản"; **lĩnh vực áp dụng** chọn nhiều giá trị từ danh mục "Lĩnh vực mua sắm" (bỏ trống = chung mọi lĩnh vực). Giá trị không có trong danh mục bị từ chối; quản trị viên thêm vào Danh mục dùng chung trước.
- Dữ liệu khởi tạo chỉ có 3 văn bản nền tảng (Luật Đấu thầu 22/2023/QH15, Nghị định 24/2024/NĐ-CP, Luật cũ 43/2013/QH13), **không kèm nội dung điều khoản và đều chưa đối chiếu**. Cần bổ sung các nghị định, thông tư hiện hành khác và đối chiếu với nguồn chính thức.
- Migration `LegalLibrary` thêm 4 bảng, `LegalDocumentFields` thêm bảng lĩnh vực (chép giá trị cũ rồi bỏ cột Topic); tự sao lưu trước khi áp.

## 10. Gói có nhiều lĩnh vực

Gói mua sắm có **một lĩnh vực chính** (quyết định bộ hạn mức & thời gian thực hiện, danh mục "Lĩnh vực mua sắm") và có thể thêm **các lĩnh vực khác** (gói hỗn hợp).
- Lọc theo lĩnh vực ở danh sách gói, tiến độ gói, dự toán – thực tế khớp cả lĩnh vực chính lẫn lĩnh vực bổ sung.
- **Thời gian chuẩn bị HSDT tối thiểu theo luật** (khi lập HSMT, bản kiểm tra khi đăng, sửa đổi HSMT, báo cáo vi phạm mốc thời gian) lấy lĩnh vực **chặt nhất** trong các lĩnh vực của gói.
- **Hạn mức & thời gian thực hiện gói (tiến độ), phân tích chi tiêu, tiết kiệm và chấm rủi ro gói vẫn tính theo lĩnh vực chính.** Muốn áp bộ hạn mức khác cho gói hỗn hợp, đổi lĩnh vực chính.
- Migration `PackageFields` thêm bảng lĩnh vực bổ sung (tự sao lưu trước khi áp); giá trị đang dùng cũng được nạp vào danh mục "Lĩnh vực mua sắm".

Lưu ý đổi tên: danh mục "Lĩnh vực gói (loại mua sắm)" nay có tên **"Lĩnh vực mua sắm"** (giá trị không đổi). **Nguồn vốn, Loại hợp đồng, Tổ triển khai** của gói nay chọn từ danh mục dùng chung (không còn gõ tự do); giá trị đang dùng trên gói hiện có được tự nạp vào danh mục khi khởi động. Giá trị ngoài danh mục bị từ chối khi lưu gói; muốn dùng giá trị mới, thêm vào Danh mục dùng chung trước.

## 11. Lĩnh vực mua sắm theo loại hình của luật

Danh mục "Lĩnh vực mua sắm" chỉ gồm 5 loại hình theo Luật Đấu thầu: **Hàng hóa, Xây lắp, Dịch vụ tư vấn, Dịch vụ phi tư vấn, Hỗn hợp**. Lĩnh vực quyết định bộ hạn mức & thời gian thực hiện và mốc thời gian theo luật, nên phải bám đúng loại hình luật. **Loại hàng cụ thể (thiết bị CNTT, văn phòng phẩm, vật tư…) thuộc "Hàng hóa & nhóm hàng"**, dùng cho phân tích chi tiêu, không thêm vào lĩnh vực.
- Gợi ý lĩnh vực khi lập gói: xây dựng / thi công → Xây lắp; tư vấn / thiết kế / giám sát → Dịch vụ tư vấn; dịch vụ, bảo trì, sửa chữa, vệ sinh, bảo vệ, thuê → Dịch vụ phi tư vấn; còn lại → Hàng hóa. Gói gồm nhiều loại hình: chọn lĩnh vực chính + lĩnh vực khác (hoặc "Hỗn hợp" cho EPC).
- Hai mục cũ "Thiết bị & phần mềm CNTT" và "Bảo trì, sửa chữa" đã bỏ khỏi danh mục; 22 gói đã chuyển (18 gói CNTT → Hàng hóa, trong đó bản quyền Microsoft 365 thuê bao hằng năm → Dịch vụ phi tư vấn; 4 gói bảo trì, sửa chữa → Dịch vụ phi tư vấn). Nhóm hàng "Bảo trì, sửa chữa" đã thêm dưới "Dịch vụ & phần mềm". Môi trường khác đang dùng hai mục cũ cần chuyển gói tương tự trước khi bỏ mục khỏi danh mục.

## 12. Dữ liệu mẫu khối lượng lớn

Trang Dữ liệu mẫu (Quản trị) có nút **Nạp thêm dữ liệu khối lượng lớn** (dùng sau khi nạp bộ mẫu chính): thêm 40 nhà cung cấp (mã `NCC-B…`, MST hợp lệ, hồ sơ pháp lý, một số NCC chờ thẩm định / tạm ngưng / chứng chỉ sắp hết hạn), 87 hàng hóa (mã `MB-…`, thêm 2 nhóm hàng Vật tư điện – nước và An toàn – PCCC) và khoảng 500 đơn hàng trong 18 tháng kèm đề nghị, phiếu nhận hàng (có hàng lỗi, nhận một phần), hóa đơn (một số lệch giá), đề nghị thanh toán ở đủ trạng thái, đánh giá NCC, giá lịch sử và xuất kho 11 tháng cho 18 mặt hàng. Chứng từ đánh số `MAU-…-B…` nên bị gỡ cùng "Gỡ dữ liệu mẫu"; NCC / hàng hóa `NCC-B…` / `MB-…` cũng được gỡ theo. Số liệu sinh ngẫu nhiên cố định (cùng kết quả mỗi lần nạp), chỉ để thử tải và báo cáo, **không dùng làm số liệu thật**. Sau khi nạp nên bấm "Chấm lại ngay" ở Rủi ro nhà cung cấp.

## 13. Bộ lọc thời gian dùng chung

Các danh sách chính có bộ lọc: **Năm**, **Từ ngày – Đến ngày** (một đầu để trống = không giới hạn; "Đến ngày" tính trọn ngày), và **Chọn nhanh** (hôm nay, 7 / 30 / 90 ngày qua, tháng này, tháng trước, quý này, từ đầu năm, xóa lọc). Nhập khoảng ngày thì bỏ qua năm; từ ngày lớn hơn đến ngày thì tự đổi chỗ và báo. Ngày dùng để lọc: PR – ngày đề nghị; PO – ngày đặt hàng; RFQ – ngày phát hành; gói mua sắm, gói thầu, KHLCNT, RFI/RFP – ngày tạo; hợp đồng – ngày ký; phiếu nhận hàng – ngày nhận; hóa đơn – ngày hóa đơn; thanh toán – ngày đề nghị; nghiệm thu – ngày nghiệm thu; đấu giá – giờ bắt đầu. Kèm bộ lọc theo ngữ cảnh: nhà cung cấp, hình thức, phòng ban, mức độ, người phụ trách, loại thanh toán, từ khóa. Trang đề nghị mua hàng giữ điều kiện lọc khi chuyển trang. **Chưa áp dụng:** Theo dõi tiết kiệm và Tờ trình chỉ định (đã lọc theo năm, vì chỉ tiêu / báo cáo tính theo năm); trên trang Hóa đơn và Thanh toán, bấm nút / thẻ trạng thái sẽ đặt lại điều kiện thời gian; ngược lại, lọc thời gian sau khi đã chọn trạng thái thì vẫn giữ trạng thái đó.

## 14. Số dòng mỗi trang

Mọi danh sách đều chọn được số dòng mỗi trang. Bảng phân trang phía trình duyệt (hầu hết danh sách) có ô chọn 10 / 25 / 50 / 100 / Tất cả ở chân bảng, được nhớ theo từng bảng trong trình duyệt. Hai danh sách phân trang phía máy chủ (**Đề nghị mua hàng**, **Thông báo**) có ô "Hiển thị … dòng / trang" (10, 15, 25, 30, 50, 100), hiển thị khoảng đang xem ("101–150 / 611"), nhảy trang có rút gọn (1 2 3 … 13) và **nhớ lựa chọn bằng cookie** `eproc.pagesize` (1 năm); giá trị ngoài danh sách trên URL bị bỏ qua, trang vượt quá tự về trang cuối. Mặc định: đề nghị mua hàng 15 dòng, thông báo 30 dòng.

## 15. Xuất Excel cho bảng

Mọi bảng danh sách trên màn hình nội bộ có nút **Xuất Excel** cạnh nút "Cột". File xuất đúng như đang thấy: **các cột đang hiện, theo thứ tự đang sắp, và mọi dòng** (kể cả dòng ở trang khác của phân trang phía trình duyệt), kèm dòng tổng ở chân bảng. Trình duyệt gửi chữ hiển thị tới `POST /Export/Table` (có chống giả mạo yêu cầu, tối đa 50.000 dòng × 80 cột); máy chủ dựng file `.xlsx` và **nhận kiểu**: cột mà mọi ô đều là ngày (dd/MM/yyyy), phần trăm hoặc số (định dạng Việt "1.234.567,5" hay Anh "1,234,567.5", bỏ đuôi đ / VND / %) được ghi đúng kiểu để tính toán và sắp xếp trong Excel; mã có số 0 đứng đầu (MST, số điện thoại, số tài khoản) và chuỗi số dài giữ nguyên là chữ; không bao giờ ghi công thức. **Đề nghị mua hàng** phân trang phía máy chủ nên có nút **Xuất Excel** riêng xuất toàn bộ kết quả lọc (mọi trang, tối đa 20.000 dòng, có dòng tổng). Bảng tắt xuất bằng `data-export="off"`; cổng nhà cung cấp không có nút này.

## 16. Sổ tay hướng dẫn sử dụng

Trang **Sổ tay hướng dẫn** (tên của bạn → Sổ tay hướng dẫn, hoặc Thiết lập → Sổ tay hướng dẫn; địa chỉ `/Guide`) dành cho mọi người dùng nội bộ: 12 chương theo thứ tự làm việc (bắt đầu, thao tác chung, đề nghị mua hàng, kế hoạch & gói, lựa chọn nhà cung cấp, hợp đồng, đặt hàng – thanh toán, nhà cung cấp & giá, cổng nhà cung cấp, báo cáo, quản trị, hỏi đáp). Mỗi mục có: ai làm, mục đích, các bước đánh số, lưu ý, ảnh chụp màn hình (bấm để phóng to) và nút mở thẳng chức năng. Có ô tìm kiếm lọc theo nội dung, nút **In / lưu PDF**. Nội dung sổ tay hiện bằng tiếng Việt (khung giao diện có bản tiếng Anh).

**Cập nhật nội dung:** sửa `Infrastructure/GuideContent.cs` (chữ `**đậm**`, mỗi mục khai ảnh bằng tên tệp không đuôi). **Cập nhật ảnh:** ảnh nằm ở `wwwroot/guide/*.png`, chụp từ dữ liệu mẫu (MAU-…) ở độ phân giải 1366×820 bằng Edge chạy chế độ headless trên bản HTML đã đăng nhập; chụp lại khi giao diện đổi. Bộ kiểm thử `GuideContentTests` bảo đảm khóa không trùng, dấu đậm cân đối, liên kết nội bộ và mọi ảnh được tham chiếu đều có tệp.

**Bản chi tiết (lần 2):** sổ tay có 15 chương (gồm chương Holding – nhiều pháp nhân), thêm *Tổng quan quy trình và quy tắc hệ thống* (chuỗi nghiệp vụ, việc hằng ngày từng vai trò, bảng ngưỡng mặc định, cách đọc số chứng từ, bảng trạng thái mọi loại chứng từ, in ấn / xuất file) và *Tình huống mẫu theo giá trị* (mua nhỏ, chào hàng cạnh tranh, đấu thầu, khẩn cấp / độc quyền, hợp đồng khung, bổ sung tồn kho). Mỗi mục có thêm: **bảng trường và nút trên màn hình** (tên – ý nghĩa – quy tắc), **bảng trạng thái** (ý nghĩa – bước tiếp theo), **quy tắc hệ thống tự kiểm tra**, **ví dụ làm từng bước** và **sự cố thường gặp**; ảnh chính có **số đỏ chú thích** khớp với danh sách bên dưới ảnh. Phần chi tiết nằm ở `GuideExtras.cs`, `GuideExtras2.cs` (định dạng chuỗi "Tên|Ý nghĩa|Quy tắc"; trạng thái "Trạng thái|Ý nghĩa|Bước tiếp"; sự cố "Triệu chứng|Cách xử lý"). Số liệu ngưỡng ghi theo cấu hình mặc định; nếu đổi cấu hình (appsettings, Ma trận phê duyệt, Mốc thời gian theo luật) thì cập nhật lại các mục này. Ảnh có số đỏ được chụp bằng cách chèn chú thích vào bản HTML trước khi chụp (Edge headless).

## 17. Holding nhiều pháp nhân

Hệ thống phục vụ nhiều pháp nhân trong một tập đoàn (bảng `LegalEntities`). **Tách theo pháp nhân:** đề nghị, kế hoạch năm, ngân sách, gói, KHLCNT, chào giá / chỉ định / đấu thầu / sơ tuyển / đấu giá / RFI, hợp đồng, nghiệm thu, quyết toán, đơn hàng, nhận hàng, hóa đơn, thanh toán, cơ cấu tổ chức, tồn kho, tiết kiệm – mỗi bảng có cột `CompanyId` (giao diện `IEntityScoped`), bộ lọc truy vấn toàn cục của `EProcDbContext` chỉ trả chứng từ của pháp nhân đang chọn, `SaveChanges` tự gán `CompanyId` cho chứng từ mới và **chặn sửa / xóa** chứng từ pháp nhân khác. **Dùng chung:** nhà cung cấp, hàng hóa, danh mục, thư viện pháp lý, điều khoản chuẩn, tỷ giá, ngân hàng giá, tiêu chí, tài khoản người dùng.

**Pháp nhân đang làm việc** do `EntityContextMiddleware` xác định mỗi yêu cầu từ cookie `eproc.entity` đối chiếu bảng `UserEntities` (người dùng – pháp nhân, có pháp nhân mặc định) và cờ `Users.IsGroupLevel` (cấp tập đoàn: xem hợp nhất `all` và chuyển sang bất kỳ pháp nhân nào). Không có ngữ cảnh pháp nhân (tác vụ nền, cổng nhà cung cấp, kiểm thử) thì không lọc. Chứng từ tạo khi xem hợp nhất thuộc pháp nhân mặc định của người dùng.

**Cấu hình:** `SettingsStore` đọc khóa `key@{id pháp nhân}` trước rồi mới tới `key` (mặc định tập đoàn); lưu khi đứng trong một pháp nhân thì ghi đè riêng, lưu ở chế độ hợp nhất thì đặt mặc định. Mã tự sinh luôn dùng chung. Hạn mức phê duyệt (`ApprovalLimits.CompanyId`, 0 = mặc định tập đoàn) tra theo thứ tự pháp nhân + phòng ban → pháp nhân → tập đoàn + phòng ban → tập đoàn → appsettings. **Số chứng từ:** pháp nhân bật "thêm mã pháp nhân" có số dạng `ABC-PR-2026-0001` (đếm riêng); pháp nhân gốc `HQ` (Id 1) giữ số cũ.

**Nâng cấp:** migration `LegalEntities` tạo pháp nhân gốc Id 1, gán mọi chứng từ và người dùng hiện có vào đó, đặt `admin`, `director` là cấp tập đoàn. **Quản trị:** Thiết lập → Pháp nhân của tập đoàn (thêm / sửa / ngừng, xóa cấu hình riêng, nạp dữ liệu mẫu ABC, XYZ), Phân quyền người dùng (gán pháp nhân, mặc định, cấp tập đoàn), Báo cáo → Báo cáo hợp nhất theo pháp nhân. **Chưa có:** mua bán nội bộ giữa pháp nhân, gói / hợp đồng khung dùng chung nhiều pháp nhân, cổng API ERP gắn theo pháp nhân (API hiện không lọc). Ghi chú kỹ thuật: lọc chạy trên các bảng gốc; bảng dòng chi tiết đi theo chứng từ cha; `FindAsync` vẫn qua bộ lọc nên truy cập trực tiếp theo Id của chứng từ pháp nhân khác trả về không tìm thấy.

## 18. Kiểm thử trình duyệt và đo hiệu năng trước khi nâng cấp

**Kiểm thử trình duyệt (Playwright, Chromium trong Docker):** `bash tests/e2e/run.sh` (gồm `e2e.js`, `glossary.js`, `password.js`; hệ thống chạy ở cổng 8110 và đã nạp dữ liệu mẫu; `SKIP_SLOW=1` bỏ bước chờ ngắt phiên, `ONLY=3,4` chạy riêng từng nhóm, `EPROC_URL` đổi địa chỉ). 44 kiểm tra: đăng nhập và phân quyền theo vai trò, quét 28 trang chính (lỗi 5xx / JavaScript), tạo PR → gửi duyệt → duyệt, nhập Excel (kiểm tra / bỏ qua lỗi / trùng), khóa tài khoản ngắt phiên, cổng nhà cung cấp. Dữ liệu thử có tiền tố `E2E` và được dọn sau khi chạy (`tests/e2e/cleanup.sql`). Mã thoát khác 0 nếu có kiểm tra thất bại, dùng được trong CI.

**Đo hiệu năng với dữ liệu lớn:** nạp `scripts/perf-seed.sql` (`-v N=30000`) bằng sqlcmd để nhân bản PO, PR, hóa đơn (số `PERF-xxxxxx`) và nhật ký; mở các trang danh sách đo thời gian; dọn bằng `scripts/perf-clean.sql` (xóa các chứng từ PERF-*). Chỉ chạy trên môi trường thử.

**Kết quả đo gần nhất (30.000 PO / PR / hóa đơn, 230.000 dòng nhật ký):** PO 0,07 giây, hóa đơn 2 giây, hộp duyệt 5 giây, gói mua sắm 2,7 giây, trang chủ 1,6 giây. Chưa đo các danh sách còn lại ở quy mô này.

## 19. Nhập dữ liệu nền, bàn giao nhân sự, xuất bút toán

- **Nhập Excel** (`/DataImport`): chỉ thêm mới, không ghi đè; 6 loại NCC / hàng hóa / tồn kho đầu kỳ / ngân sách / hợp đồng / đơn hàng đang mở (ba loại sau cùng chỉ Quản trị / Giám đốc); kiểm tra rồi mới ghi; mọi bản ghi ở Nhật ký thay đổi dữ liệu.
- **Bàn giao** (`/Handover`, Quản trị): khóa tài khoản trong Phân quyền người dùng → phiên đang mở bị ngắt sau tối đa 30 giây, ủy quyền liên quan bị thu hồi; chuyển chứng từ còn mở sang người khác theo pháp nhân.
- **Xuất bút toán** (`/Accounting`, Kế toán): tài khoản mặc định theo Thông tư 200 do kế toán trưởng xác nhận; mỗi đợt xuất đánh dấu chứng từ (cột `AccountingBatchId` trên hóa đơn, chi tiền, hóa đơn ghi có); gỡ đánh dấu bằng SQL nếu cần xuất lại (xóa mã đợt trên chứng từ rồi xóa dòng `AccountingBatches`).
- **File hóa đơn đính kèm** nằm cùng bảng `Invoices` nhưng được nạp riêng (table splitting) để danh sách không đọc file.

## 20. Nội dung trang «Từ viết tắt & quy trình»

Quản trị chỉnh nội dung tại `/Glossary/Manage` (thêm / sửa / ẩn / khôi phục thuật ngữ và quy trình). Chỉnh sửa lưu trong bảng `AppSettings` (khóa `glossary`, dùng chung toàn tập đoàn, không cần migration); nội dung gốc nằm trong `Infrastructure/Glossary.cs`. Xóa dòng `glossary` trong `AppSettings` hoặc bấm **Khôi phục toàn bộ** để về nội dung gốc. Bộ kiểm thử trình duyệt `tests/e2e/glossary.js` bấm **Khôi phục toàn bộ** ở cuối nên chỉ chạy trên môi trường thử.

Mọi thay đổi được ghi vào bảng `GlossaryChanges` (người sửa, thời gian, nội dung trước / sau) và xem tại `/Glossary/History`; có thể khôi phục một mục về trạng thái trước một thay đổi. Lịch sử không tự xóa.

**Chạy tự động trên GitHub:** job `e2e` trong `.github/workflows/ci.yml` dựng bản Docker, chạy `tests/e2e/ci-prepare.sh` (chờ sẵn sàng, nạp dữ liệu mẫu) rồi chạy các bộ kiểm thử. Job này **bắt buộc**: một bài lỗi là CI lỗi, và các bài sau bài đó không chạy. Bộ `password.js` làm mọi người dùng khác bị buộc đổi mật khẩu nên phải chạy cuối; `cleanup.sql` gỡ cờ này khi chạy cục bộ.

## 21. Phân trang, chỉ mục và đo hiệu năng (cập nhật)

- Hai chục màn hình danh sách dùng chung cơ chế phân trang phía máy chủ `Paging.PageAsync` (`?page=&pageSize=`, giữ nguyên bộ lọc, ghi nhớ cỡ trang theo người dùng). Danh sách mới nên dùng lại: truy vấn đã sắp xếp → `await q.OrderBy(...).PageAsync(this)` và thêm `<partial name="_PagerQs" />` vào view (đặt `data-paging="off"` cho bảng để tắt phân trang phía trình duyệt).
- Chỉ mục theo trạng thái được thêm cho PR, PO, hóa đơn, RFQ, gói thầu, chỉ định thầu (migration `StatusIndexes`); tạo chỉ mục trên bảng lớn có thể mất vài chục giây khi nâng cấp.
- `scripts/perf-seed.sql` tạo các chứng từ **độc lập** (bỏ liên kết gói / hợp đồng / PR và `Method`): nếu giữ liên kết thì hàng chục nghìn PO cùng trỏ vào vài chục PR / gói – không giống dữ liệu thật và làm số đo sai lệch; nếu để `Method` mà không có gói thì bước nâng cấp dữ liệu cũ khi khởi động (`Packages.EnsureLegacyAsync`) sẽ **sinh một gói cho từng PR**. Luôn dọn bằng `scripts/perf-clean.sql` (PO, PR, hóa đơn, nhật ký `PERF-*`) sau khi đo.
- Kết quả đo gần nhất (30.000 PO / PR / hóa đơn): Dashboard 0,15 giây; hộp duyệt 1,2 giây; hóa đơn, PO, PR, hợp đồng, NCC, hàng hóa, gói mua sắm và các danh sách khác 20–110 ms.

## 22. Mật khẩu hết hạn / buộc đổi

`Users.PasswordChangedAt` và `Users.MustChangePassword` (migration `PasswordLifecycle`); chính sách ở `Settings/Security` (khóa `security`: `PasswordMaxAgeDays`, `ForceChangeOnReset`). Middleware `PasswordChangeEnforcementMiddleware` chuyển người bị buộc tới `/Account/ChangePassword?forced=1` (tra cứu qua bộ đệm 30 giây nên áp dụng gần như tức thì). Gỡ khẩn cấp bằng SQL: `UPDATE Users SET MustChangePassword = 0` và đặt `PasswordMaxAgeDays` về 0 trong `AppSettings`.

## 23. Xuất toàn bộ kết quả lọc, lưu trữ theo lô, mật khẩu cổng NCC

- **Xuất toàn bộ kết quả lọc**: danh sách dùng `Paging.PageAsync` có nút xuất mọi dòng khớp bộ lọc (`?exportAll=1`, tối đa `Paging.MaxExport` = 5.000 dòng): máy chủ trả toàn bộ dòng, trình duyệt tự bấm nút Xuất Excel của bảng rồi quay về danh sách thường. Nhiều hơn 5.000 dòng thì file bị cắt và trang báo rõ; dùng báo cáo / API cho khối lượng lớn.
- **Sổ lưu trữ** (`ArchiveController.RowsAsync`) tính theo lô cho tối đa 500 gói bằng vài truy vấn; `RowAsync` (từng gói) vẫn dùng cho gói hồ sơ xuất ZIP. Hai cách đã được so sánh trên dữ liệu mẫu và cho kết quả giống hệt.
- **Mật khẩu cổng NCC**: `VendorUsers.PasswordChangedAt` / `MustChangePassword` (migration `PasswordLifecycle`), chính sách hết hạn dùng chung với tài khoản nội bộ. Mua hàng bấm **Đặt lại mật khẩu** ở chi tiết NCC: mật khẩu tạm hiện một lần (qua `TempData`, không ghi nhật ký; `PasswordHash` luôn được che trong nhật ký thay đổi) và NCC chỉ vào được trang Hồ sơ cho tới khi đổi. Chưa có luồng «quên mật khẩu» tự phục vụ qua email.
- **Nhập Excel**: thêm cột tùy chọn của hợp đồng (giữ lại, bảo lãnh thực hiện, hết hạn bảo hành) và loại «Mốc thanh toán hợp đồng».
- `scripts/perf-seed.sql` nay tạo cả dòng hàng cho PO đo (để báo cáo chi tiêu / GRNI có dữ liệu); `perf-clean.sql` xóa chúng.

## 24. Nhập hợp đồng đầy đủ từ Excel

Thứ tự nên nhập khi chuyển từ hệ thống cũ: NCC → hàng hóa → **hợp đồng** (kèm cột phạt chậm giao, thu hồi tạm ứng, bảo đảm thực hiện) → **mốc thanh toán** → **bảo lãnh** → **điều khoản** (phạt chi tiết) → **công thức điều chỉnh giá** → **kỳ điều chỉnh giá** → đơn hàng đang mở → tồn kho đầu kỳ. Mỗi bước kiểm tra sự tồn tại của bước trước (theo số hợp đồng / mã số thuế / mã hàng).

- Kỳ điều chỉnh giá và hợp đồng: chỉ Quản trị / Giám đốc nhập (đi thẳng vào trạng thái đang thực hiện hoặc, với kỳ điều chỉnh, chờ duyệt / đã duyệt). Đánh số kỳ điều chỉnh theo mẫu `DCG` ở Thiết lập → Mã tự sinh.
- Kỳ điều chỉnh «Đã duyệt» làm phần tăng đủ điều kiện đề nghị thanh toán: **không** nhập kỳ đã thanh toán ở hệ thống cũ. Hợp đồng đã quyết toán không nhận kỳ mới.
- Các bản ghi mang ghi chú «Nhập từ hệ thống cũ» và nằm trong Nhật ký thay đổi dữ liệu; xóa / sửa bằng màn hình hợp đồng như bản ghi thường.

## 25. Nhập hợp đồng: nghĩa vụ, KPI, nghiệm thu dịch vụ, hợp đồng đã đóng

Mở rộng thứ tự ở mục 24: … → kỳ điều chỉnh giá → **nghĩa vụ** → **chỉ tiêu KPI** → **kết quả đo KPI** → **nghiệm thu dịch vụ** (cần mốc thanh toán đã có nếu gắn đợt) → đơn hàng → tồn kho.

- Biên bản nghiệm thu «Đã xác nhận» có `DecidedBy` là người nhập và ghi chú «Nhập từ hệ thống cũ (đã xác nhận)»; đủ điều kiện làm căn cứ thanh toán đợt – chỉ Quản trị / Giám đốc nhập.
- Kết quả đo KPI chỉ phục vụ gợi ý phạt khi quyết toán (`ContractLifecycle.SuggestedPenalty`).
- Hợp đồng trạng thái Chấm dứt / Đã thanh lý nhập không kèm bản ghi quyết toán; các loại nhập khác từ chối gắn vào hợp đồng đã đóng.
- **Không** có nhập hàng loạt cho quyết toán, phiếu nhận hàng và thanh toán (sổ tiền thực tế, nhập từ hệ thống cũ nên đối chiếu số dư thay vì tái tạo từng bút toán).

## 26. Dashboard dạng widget và phạm vi pháp nhân của báo cáo động

- Bố cục lưu ở bảng `DashboardLayouts` (migration `DashboardLayouts` và `DashboardLayoutCompany`): mỗi người (`UserId`) hoặc vai trò (`Role`) có một dòng dùng chung (`CompanyId` = 0) và có thể thêm một dòng cho từng pháp nhân. Xóa dòng là quay về mặc định; JSON hỏng cũng tự quay về mặc định.
- Mỗi widget tải dữ liệu riêng; widget lỗi chỉ hiện thông báo trong ô của nó, chi tiết nằm ở log (`Không tải được widget`).
- **Báo cáo động lọc theo pháp nhân đang làm việc** (trình thiết kế, xuất Excel / SQL và widget). Trước bản này SQL của báo cáo động không lọc pháp nhân; khi nâng cấp hệ thống nhiều pháp nhân, số liệu của người không ở cấp tập đoàn sẽ nhỏ hơn trước. Thêm nguồn dữ liệu mới thì phải khai báo `EntityColumn` (test `ReportScopeTests` bắt thiếu sót).

## 27. API và ứng dụng điện thoại

- Mã nguồn ứng dụng ở `mobile/` (Flutter, xem `mobile/README.md`); API ở `/api/mobile` (`MobileApiController`).
- Xác thực bằng header `Authorization: Bearer …`; **không** nhận cookie web và mã này không mở được trang web. Bảng `MobileSessions` chỉ lưu bản băm SHA-256.
- Phiên hết hạn sau 30 ngày hoặc 7 ngày không dùng; khóa tài khoản, đổi mật khẩu, chính sách bắt đổi mật khẩu / bắt 2FA có hiệu lực ngay. Thu hồi mọi phiên của một người: `UPDATE MobileSessions SET RevokedAt = GETDATE() WHERE UserId = …`.
- Đăng nhập giới hạn 20 lần / phút / địa chỉ máy, cộng với khóa tài khoản sau nhiều lần sai.
- Phân quyền theo vai trò (Thiết lập → Phân quyền) áp cả cho API: tắt chức năng đề nghị / đơn hàng thì ứng dụng cũng không dùng được. Chọn pháp nhân bằng header `X-Entity` (đối chiếu danh sách được phép).
- Duyệt đề nghị / đơn hàng dùng chung `ApprovalRules`, `ApprovalDecisions` với web. Bảy loại hồ sơ còn lại và việc lập đề nghị **gọi thẳng action của web** (`MobileApiController.Web.cs`): bộ lọc MVC không chạy nên API tự kiểm vai trò, phân quyền chức năng và chữ ký – thêm loại mới phải giữ đủ ba bước này.
- Đổi mật khẩu (`auth/password`) gọi được khi chưa đăng nhập để xử lý tài khoản bị buộc đổi: cần mật khẩu hiện tại (và mã 2FA), cùng khóa tài khoản và giới hạn tần suất như đăng nhập.
- Thông báo trên máy do ứng dụng tự hỏi máy chủ (mỗi phút khi đang mở, 15 phút khi đã đóng); không gửi dữ liệu qua dịch vụ đẩy bên ngoài.
- CI có job `mobile` (phân tích, kiểm thử, build APK debug + release, đính kèm APK ký bằng khóa debug để thử).
- Thiết bị đăng nhập: `GET /api/mobile/sessions`, `POST sessions/{id}/revoke`; quản trị thu hồi thay người dùng ở Thiết lập → Người dùng → sửa. Xác thực hai lớp: `auth/2fa`, `/start`, `/confirm`, `/disable` (dùng chung `TwoFactorService` với web; bật xong phiên đang dùng được coi là đã qua bước hai, các phiên khác phải đăng nhập lại kèm mã).
- Tệp đính kèm: `GET attachments?type=&id=`, `attachments/{id}/download`, đúng quyền như web (Mua hàng, Giám đốc, Quản trị).
- Ứng dụng giữ bản tải gần nhất (kho bảo mật của máy, xóa khi đăng xuất) để xem khi mất mạng.
- Phát hành: ký bằng `android/key.properties` (không đưa vào git), đặt `EPROC_REQUIRE_RELEASE_KEY=1` ở máy build chính thức. Xem `mobile/README.md`.
- Bắt buộc **HTTPS** ở môi trường thật.

## 28. Giao diện: thông báo của hệ thống, menu ngang, màn hình hẹp

- Hộp xác nhận, thông báo nổi và nhắc nhập liệu do `wwwroot/js/dialogs.js` (không dùng `alert` / `confirm` / bong bóng của trình duyệt). Dùng `data-confirm="…"` trên form hoặc nút; test `NoBrowserDialogTests` chặn việc dùng lại hộp thoại trình duyệt.
- Menu ngang (trên / dưới) luôn một hàng, thiếu chỗ thì thu dần rồi dồn vào "Mục khác" (`fitHorizontalNav` trong `site.js`).
- Chỉ báo độ mạnh mật khẩu (`password-meter.js`): thêm thuộc tính `data-password-meter` vào ô mật khẩu mới; số ký tự tối thiểu lấy từ `PasswordPolicy.MinLength`.
- Kiểm thử `narrow.js` mở mọi trang trong menu ở 390px và 768px và báo trang nào tràn ngang – thêm trang mới thì chạy lại.

## 29. Ứng dụng điện thoại: duyệt thêm loại hồ sơ, ký bằng sinh trắc, bảo mật máy, ngôn ngữ, cập nhật

- **Thêm 8 loại chờ duyệt** (`MobileApiController.More.cs`): thanh toán, hóa đơn (ngoại lệ), đổi tài khoản NCC, kế hoạch năm, chuyển ngân sách, phụ lục / quyết toán / điều chỉnh giá hợp đồng. Chỉ Quản trị / Giám đốc, và chỉ khi chức năng tương ứng chưa bị tắt ở Phân quyền. Chuyển ngân sách không đòi chữ ký (giống web); loại khác ký như thường. Hóa đơn từ chối và đổi tài khoản NCC do Kế toán xử lý vẫn làm trên web.
- **Khóa ký thiết bị:** `POST auth/signing-key {password}` cấp khóa ngẫu nhiên, máy chủ chỉ lưu SHA-256 (`MobileSessions.SignHash`), khóa chỉ dùng được ở đúng phiên đó. Ứng dụng cất khóa trong kho bảo mật và chỉ lấy ra sau khi người dùng xác nhận vân tay / khuôn mặt, rồi gửi `signKey` thay cho mật khẩu. Đổi mật khẩu, đăng xuất, thu hồi phiên hoặc `auth/signing-key/clear` làm khóa mất hiệu lực. Không có sinh trắc thì vẫn ký bằng mật khẩu.
- **Khóa ứng dụng** (vân tay / PIN của máy) và **chặn chụp màn hình** (`FLAG_SECURE`, tự tắt ở bản debug) làm ở phía máy, không có cấu hình máy chủ.
- **Duyệt hàng loạt:** ứng dụng duyệt lần lượt từng hồ sơ đã chọn bằng một lần ký; hồ sơ nào lỗi thì báo riêng, không dừng cả lô.
- **Danh sách:** tham số `?take=N` (mặc định 50, tối đa 500); ứng dụng tải 30 dòng, "Tải thêm" mỗi lần 30. Lọc / sắp xếp thực hiện trên máy.
- **Ủy quyền trong ứng dụng:** `delegations`, `delegations/candidates`, `POST delegations`, `POST delegations/{id}/revoke` gọi lại action của web nên giữ nguyên quy tắc (tối đa 90 ngày, không ủy quyền cho nhân viên mua hàng, trưởng bộ phận chỉ trong phòng).
- **Ngôn ngữ:** ứng dụng gửi `Accept-Language`; `MobileLanguageAttribute` đặt ngôn ngữ cho phản hồi và thông báo lỗi dịch qua `I18n` (`I18n.En.Ext18.cs`). Tên hồ sơ, tiêu đề và dữ liệu nhập vẫn giữ nguyên.
- **Phiên bản:** `GET /api/mobile/version` (không cần đăng nhập) đọc cấu hình `Mobile:MinVersion`, `Mobile:LatestVersion`, `Mobile:UpdateUrl`. Bản thấp hơn `MinVersion` bị chặn kèm nút tải bản mới; thấp hơn `LatestVersion` chỉ hiện dải nhắc. Để trống = không kiểm tra.
- **Báo lỗi tự lưu:** ứng dụng gửi lỗi chưa xử lý tới `POST errors` (tối đa 200 / giờ, bảng `MobileErrorReports`; không gửi dịch vụ ngoài). Quản trị xem và xóa ở menu **Lỗi ứng dụng điện thoại** (`MobileReportsController`).
- Kiểm thử: `tests/e2e/mobile-more.js` (cần dữ liệu `seed-mobile-more.sql`, `run.sh` tự nạp và dọn), `MobileMoreTests`, `mobile/test/{device,more,release}_test.dart`.
- **Chưa làm:** bản iPhone (cần máy Mac và tài khoản Apple), thông báo đẩy Firebase (cần dự án Firebase của đơn vị).

## 30. Ứng dụng điện thoại: quét mã vạch / QR nhận hàng

- **Mã vạch mặt hàng:** trường `Item.Barcode` (Danh mục → Mặt hàng, nhập tay hoặc dán từ máy quét). Duy nhất trong danh mục (chỉ mục lọc `Barcode IS NOT NULL`); trùng thì báo "Mã vạch đã gán cho mặt hàng khác". Nhập Excel hàng hóa có cột Mã vạch (tùy chọn, định dạng ô là Văn bản) – chỉ áp dụng cho mặt hàng mới, mã hàng đã có thì bỏ qua cả dòng.
- **QR đơn hàng:** trang in PO có mã QR chứa `EPROC:PO:<Số PO>` (QRCoder, tạo trên máy chủ, không gọi dịch vụ ngoài). Quét ở ứng dụng để mở thẳng đơn cần nhận.
- **API** (`MobileApiController.Receiving.cs`): `receiving/orders?q=` (PO đã phát hành / nhận một phần), `receiving/orders/{id}`, `receiving/lookup?code=&orderId=` (nhận ra PO hoặc mặt hàng; 404 nếu lạ, 409 nếu PO không còn nhận được), `POST receiving/orders/{id}` tạo phiếu nhập kho bằng chính action của web nên giữ kiểm tra tách nhiệm, kiểm định chất lượng và số lượng còn lại. Quyền: Quản trị / Nhân viên mua hàng và chức năng Phiếu nhập kho chưa bị tắt; `/me` trả `canReceive`.
- **Ứng dụng:** Trang chủ → "Nhận hàng" hoặc menu. Quét mã mặt hàng cộng 1 vào dòng tương ứng (không vượt số còn lại), quét QR PO để mở đơn; có đèn pin và nhập mã tay. Cần quyền Camera; từ chối quyền vẫn dùng được nhập tay.
- Kiểm thử: `ReceivingScanTests`, `tests/e2e/mobile-receiving.js` (+ `seed-receiving.sql`, `run.sh` tự nạp và dọn), `mobile/test/receiving_test.dart`.
- **Giới hạn:** đã kiểm tra thật việc mở camera ảo và nhập mã tay trên emulator; giải mã mã vạch thật bằng camera cần thử trên điện thoại thật.

## 31. Bảng danh sách: ẩn / đổi thứ tự / đổi độ rộng cột

- `wwwroot/js/grid.js` tự áp dụng cho mọi `<table class="table">` có một dòng tiêu đề. Bảng có ô nhập / ô tích trong dòng phải khai báo `data-grid="on"` (cột chứa ô nhập không ẩn được); `data-grid="off"` để loại trừ. Bảng gộp ô chỉ ẩn và đổi độ rộng, không đổi thứ tự; bảng gộp nhiều dòng không phân trang.
- **Lưu theo tài khoản** (người dùng nội bộ): bảng `UserGridPrefs` (migration `UserGridPrefs`), ghi qua `POST /GridPrefs/Save`, tối đa 500 thiết lập / người, mỗi thiết lập 4.000 ký tự. Thiết lập cũ trên trình duyệt được chuyển lên tài khoản ở lần mở đầu tiên. Cổng nhà cung cấp và trang công khai vẫn nhớ theo trình duyệt.
- Khóa nhớ = đường dẫn (mã hồ sơ thay bằng `#`) + tiêu đề cột: các trang chi tiết cùng loại dùng chung; đổi ngôn ngữ (tiêu đề khác) thì là thiết lập riêng.
- Cảm ứng: đổi độ rộng bằng cách kéo mép tiêu đề; đổi thứ tự bằng nút ▲ ▼ trong bảng **Cột**.
- Kiểm thử: `GridPrefsTests`, `tests/e2e/grid.js`.

## 32. Luồng hằng ngày: tệp của đề nghị, sao chép, định kỳ, điều chỉnh và đóng đơn hàng

- **Tệp đính kèm của đề nghị mua:** người đề nghị thêm / xóa khi đề nghị còn Nháp hoặc Bị từ chối (ở form tạo, tối đa 10 tệp mỗi lần, hoặc ở trang chi tiết). Ai xem được đề nghị thì tải được tệp, trên web và điện thoại. Quy tắc nằm ở `AttachmentRules`; loại chứng từ khác giữ quyền cũ (Mua hàng, Giám đốc).
- **Sao chép đề nghị** (`PurchaseRequests/Create?copyFrom=`): lấy giá tham khảo hiện tại, mặt hàng ngừng dùng thành dòng tự nhập, không chép tệp. Không áp dụng cho đề nghị theo hợp đồng khung.
- **Đề nghị định kỳ** (bảng `PrSchedules`, `PrScheduleService`): chạy cùng tiến trình nhắc hạn (chu kỳ `Notifications:IntervalMinutes`), nên `Notifications:BackgroundEnabled=false` thì lịch không chạy. Chỉ tạo **nháp** đứng tên người phụ trách và gửi thông báo. Máy chủ tắt qua nhiều kỳ thì chỉ tạo một đề nghị. Người phụ trách bị khóa tài khoản thì lịch tự dừng và ghi lý do.
- **Điều chỉnh đơn đã gửi NCC** (bảng `PurchaseOrderChanges`, `PoChangeRules`): đổi số lượng, đơn giá, ngày giao, địa điểm, **thêm mặt hàng**. Đơn đã nhận đủ chỉ đổi được đơn giá.
  - Áp dụng ngay: giảm số lượng / giá, đổi địa điểm, dời ngày của đơn chưa trễ, tăng số lượng còn dưới ngưỡng duyệt.
  - Trình Giám đốc (ký mật khẩu): **thêm mặt hàng**, tăng đơn giá, **đổi giá (tăng hoặc giảm) hàng đã nhận / đã có hóa đơn**, giá trị tăng vượt ngưỡng duyệt hoặc tờ trình chỉ định, vượt ngân sách (chế độ Cảnh báo), lùi ngày của đơn đã trễ (ảnh hưởng phạt chậm giao). Quản trị lập thì áp dụng ngay.
  - Chặn: thấp hơn số đã nhận; đổi giá đơn theo hợp đồng (dùng phụ lục); vượt hợp đồng, vượt khối lượng mua trực tiếp, vượt ngân sách (chế độ Chặn). Hàng thêm vào đơn theo hợp đồng phải có trong hợp đồng và đúng giá hợp đồng; vào đơn mua trực tiếp phải có trong PO tham chiếu.
  - **Chênh lệch giá sau khi có hóa đơn** (`PriceSettlement`): tính theo từng dòng hóa đơn, so giá PO lúc ghi nhận hóa đơn với giá hiện tại, trừ các chứng từ điều chỉnh đã ghi nhận; hiện ở trang đơn hàng và cổng NCC tới khi hết. Giảm giá → kế toán ghi nhận **hóa đơn ghi có** (loại Điều chỉnh giá, điền sẵn số tiền). Tăng giá → **hóa đơn điều chỉnh tăng** (`Invoices.IsPriceAdjustment`, số lượng 0, kế toán nhập hoặc NCC gửi qua cổng), đối chiếu với chênh lệch còn lại rồi thanh toán như hóa đơn thường.
  - Hóa đơn chưa lên đề nghị thanh toán được đối chiếu lại ngay khi đổi giá. Giảm giá làm hóa đơn giá cũ chuyển sang **Lệch**: hoặc từ chối để NCC xuất lại theo giá mới (khi đó không cần ghi có), hoặc Giám đốc chấp nhận rồi trừ bằng hóa đơn ghi có.
  - Mỗi đơn chỉ một phiếu chờ duyệt. Sau khi áp dụng, NCC phải xác nhận lại trên cổng; NCC không thấy lý do nội bộ và phiếu chưa duyệt. Chữ ký phê duyệt trước đó sẽ báo nội dung đã thay đổi: đúng như thiết kế, vì đơn đã khác bản được ký.
- **Đóng đơn giao thiếu:** chỉ cho đơn Nhận một phần. Số đặt hạ về số đã nhận (số cũ còn trong Lịch sử điều chỉnh), đơn thành Đã nhận đủ, ngân sách và hợp đồng khung được trả lại phần chưa giao, gói / đề nghị hoàn tất nếu không còn đơn nào dở. Trả hàng sau khi đóng thì đơn mở lại để giao bù.
- Kiểm thử: `OrderChangeTests`, `PriceSettlementTests`, `SignatureFormTests`, `tests/e2e/daily.js` (+ `seed-daily.sql`).

## 33. Luồng duyệt cấu hình được và tự chuyển cấp

- **Phạm vi:** đề nghị mua hàng và đơn mua hàng. Chứng từ khác (chỉ định thầu, đấu thầu, thanh toán, hợp đồng, điều chỉnh đơn hàng…) vẫn do Giám đốc duyệt như cũ.
- **Cấu hình:** Thiết lập → Luồng duyệt (Quản trị, `ApprovalFlowsController`). Chưa có luồng, hoặc chứng từ không khớp luồng nào đang bật, thì theo quy tắc mặc định (Trưởng bộ phận → Giám đốc theo Ma trận phê duyệt). Nút **Thử luồng** cho biết chứng từ sẽ đi luồng nào và ai duyệt.
- **Chọn luồng** (`ApprovalFlowRules.Pick`): khớp loại chứng từ, pháp nhân, phòng ban, nhóm hàng (có ít nhất một dòng thuộc nhóm hoặc nhóm con), khoảng giá trị. Nhiều luồng khớp thì ưu tiên nhóm hàng → phòng ban → pháp nhân → mức giá trị cao hơn. Phòng ban của đơn hàng lấy theo đề nghị, không có thì theo người lập đơn. Giá trị đơn hàng tính cả VAT.
- **Bước duyệt:** người duyệt là Trưởng bộ phận của phòng đề nghị, Trưởng đơn vị cấp trên (Cơ cấu tổ chức → Trưởng đơn vị), một vai trò, hoặc một người cụ thể. Các bước cùng thứ tự chạy song song, chọn tất cả phải duyệt hoặc chỉ cần một. Một người từ chối là cả chứng từ bị từ chối; gửi lại thì chạy lại từ đầu.
- **Chụp khi gửi duyệt** (bảng `ApprovalTasks`): sửa, tắt hay xóa luồng không ảnh hưởng chứng từ đang chờ.
- **Quy tắc giữ nguyên:** người lập không tự duyệt; Quản trị duyệt thay được (nhật ký ghi rõ); ủy quyền duyệt áp dụng cho cả bước giao đích danh; quyết định phải ký; phân tách nhiệm vụ và xung đột lợi ích của đơn hàng vẫn kiểm. Đề nghị do chính Trưởng bộ phận / Giám đốc lập thì bỏ qua cấp của họ. Đơn vượt giá trần hoặc vượt giá tham chiếu luôn có thêm bước Giám đốc. Đơn trong phạm vi hợp đồng / tờ trình đã duyệt không duyệt lại.
- **Tự chuyển cấp:** bước có hạn (giờ, có thể không tính thứ Bảy, Chủ nhật) và người nhận khi quá hạn. Quá hạn thì giao **thêm** cho người nhận, người duyệt ban đầu vẫn duyệt được; hệ thống không tự duyệt thay. Mỗi bước chuyển một lần. Bước không có ai duyệt được thì chuyển ngay; không có người nhận thì báo Quản trị. Quét cùng tiến trình nhắc hạn nên độ trễ tối đa bằng `Notifications:IntervalMinutes` (mặc định 30 phút); tắt `Notifications:BackgroundEnabled` thì không chuyển cấp.
- **Quyền xem:** người được giao duyệt mở được đúng chứng từ đó (kể cả vai trò vốn không xem được đơn hàng) và tệp đính kèm của đề nghị; không mở được danh sách đơn hàng.
- **Nhân sự nghỉ:** Bàn giao công việc chuyển được việc duyệt và bước luồng đang gán đích danh.
- **Hai người duyệt cùng lúc:** một người được ghi nhận, người kia nhận báo tải lại rồi duyệt tiếp.
- Kiểm thử: `ApprovalFlowTests`, `tests/e2e/approval-flow.js` (luồng thử chỉ khớp khoảng giá trị hẹp).

## 34. Chia kết quả chào giá cho nhiều nhà cung cấp

- **Phạm vi:** chào hàng cạnh tranh (RFQ). Đấu thầu và chỉ định thầu vẫn chọn một NCC.
- **Nêu trước trong thư mời:** khi tạo RFQ, tích **Cho phép chia kết quả cho nhiều nhà cung cấp**. Thư mời và cổng NCC sẽ ghi rõ; NCC được chào một phần danh mục, hoặc tích **Chỉ nhận trọn gói** (khi đó phải chào đủ và không được xét khi chia). Không tích mà vẫn chia thì chỉ xét báo giá chào đủ các dòng và luôn phải trình Giám đốc.
- **Thao tác:** mở báo giá → đánh giá kỹ thuật → So sánh & xếp hạng → **Chia cho nhiều NCC**. Chọn một phương án tính sẵn hoặc tự nhập số lượng cho từng NCC (chia được cả số lượng của một mặt hàng), nhập lý do rồi đề xuất.
- **Phương án tính sẵn** (`SplitAwards.Scenarios`): một NCC hạng 1; tốt nhất từng mặt hàng; tối đa 2 và tối đa 3 NCC với tổng thấp nhất (duyệt mọi tổ hợp); giao nhanh nhất. Phương án trùng nhau chỉ hiện một lần. Giá so sánh là giá sau VAT; phương pháp chấm điểm thì hạng của từng mặt hàng tính theo tổng điểm với đúng trọng số của RFQ.
- **Duyệt ngay** khi mọi phần đều giao cho báo giá hạng 1 của mặt hàng đó, mỗi mặt hàng đủ `MinValidQuotes` báo giá, và thư mời đã nêu việc chia. Ngược lại **trình Giám đốc** (ký mật khẩu) kèm lý do cụ thể. Giám đốc trả lại thì phân bổ bị xóa; nội dung đã đề xuất còn trong nhật ký.
- **Sau khi duyệt:** mỗi NCC một đơn hàng nháp, theo VAT, thời gian giao, điều khoản của NCC đó. Các đơn được lưu cùng lúc với kết quả RFQ.
- **Không lách ngưỡng duyệt:** khi trình duyệt hoặc điều chỉnh đơn, giá trị các đơn khác (chưa hủy) của cùng RFQ được cộng dồn để chọn luồng duyệt và so với hạn mức.
- **NCC thấy gì:** NCC trúng chỉ thấy mặt hàng và số lượng của mình; NCC không trúng thấy tên các NCC được chọn. Thông báo kết quả (bản in) cũng theo cách này.
- **Dữ liệu:** bảng `RfqAwards` chỉ có dòng khi kết quả được chia (`Rfqs.IsSplitAward`). `AwardedVendorId` khi đó là NCC nhận phần lớn nhất; báo cáo tính NCC trúng theo cả hai. Nội dung ký số của kết quả chia gồm bảng phân bổ; chữ ký của các kết quả một NCC trước đây không đổi.
- **Giá theo số lượng** (bảng `VendorQuoteTiers`): khi RFQ cho phép chia, NCC (trên cổng) hoặc người mua (khi nhập báo giá) khai thêm mức "từ số lượng – đơn giá". Đơn giá ở bảng hàng là giá khi mua đủ; giao ít hơn thì lấy mức cao nhất đạt được; mức nhỏ nhất là số lượng tối thiểu NCC nhận giao. Mua nhiều hơn không được có giá cao hơn. Không khai thì đơn giá giữ nguyên.
- **Để lại một phần:** tích "Để lại phần chưa phân bổ" khi đề xuất; luôn phải trình Giám đốc.
- **Phần chưa có nhà cung cấp** hiện ở trang RFQ, gồm phần để lại và phần của đơn hàng bị hủy (NCC từ chối thì người mua hủy đơn trước). Kết quả một NCC cũng áp dụng. Ba cách xử lý:
  - **Chuyển cho nhà cung cấp khác:** phân bổ lại riêng phần đó từ các báo giá còn lại, điền sẵn phương án rẻ nhất. NCC đã có đơn bị hủy không được xét lại; NCC chỉ nhận trọn gói chỉ được xét khi chuyển nguyên cả gói. Luôn trình Giám đốc ký; trong lúc chờ, kết quả và đơn hàng của các NCC khác giữ nguyên; trả lại thì quay về như trước. Chữ ký duyệt lần trước sẽ báo nội dung đã thay đổi: đúng như thiết kế, vì phân bổ đã khác bản được ký.
  - **Mời báo giá bổ sung:** lập RFQ nháp mới cho đúng phần thiếu, cùng gói, có liên kết hai chiều. Hủy RFQ này thì phần hàng trở lại RFQ gốc.
  - **Không mua nữa:** bắt buộc lý do.
  - Gói mua sắm chỉ tự hoàn tất khi không còn phần nào treo. Ngưỡng duyệt đơn cộng dồn cả các RFQ bổ sung.
- **Sửa RFQ:** RFQ nháp sửa được mọi nội dung trừ gói và đề nghị. RFQ đã phát hành mà chưa có báo giá nào thì **Thu hồi để sửa** (bắt buộc lý do); phát hành lại thì kiểm tra thời hạn tối thiểu như lần đầu. Nhật ký ghi những phần đã sửa. Không bỏ được NCC đã từng nộp báo giá.
- **Giới hạn:** hệ thống không tự giao cho NCC kế tiếp mà cần người mua đề xuất và Giám đốc ký. Đơn đã nhận một phần rồi đóng vì giao thiếu không trả phần thiếu về RFQ (lập đề nghị mới nếu còn cần). Đơn của kết quả một NCC đã hủy từ trước bản này không tự hiện phần thiếu. Hệ thống không gửi email cho NCC khi thu hồi RFQ: người mua tự báo.
- Kiểm thử: `SplitAwardTests`, `RfqRemainderTests`, `tests/e2e/split-award.js` (tự tạo dữ liệu, `cleanup.sql` dọn).

## 35. Gỡ dữ liệu mẫu

- **Cách làm:** Thiết lập → Dữ liệu mẫu → **Gỡ dữ liệu mẫu** (Quản trị). Sao lưu trước. Cả quá trình nằm trong một giao dịch: lỗi thì không có gì bị mất.
- **Bị xóa:** chứng từ có số `MAU-`, chứng từ bắt buộc gắn với chúng (ví dụ phiếu nhận hàng, hóa đơn, trả hàng bạn lập trên đơn mẫu, đơn đặt theo hợp đồng mẫu), cùng nhật ký, chữ ký, bình luận, tệp, việc chờ duyệt, thông báo của các chứng từ đó.
- **Được giữ:** người dùng, NCC, hàng hóa của bộ chính; chứng từ thật chỉ tham chiếu tới chứng từ mẫu (liên kết bị bỏ trống). NCC, hàng hóa của bộ khối lượng lớn và nhóm hàng mẫu bị xóa, trừ khi dữ liệu thật còn dùng.
- Sau khi gỡ, điểm NCC và điểm rủi ro được tính lại theo dữ liệu còn lại; các lần chụp điểm rủi ro cũ vẫn nằm trong lịch sử.
- **Kỹ thuật:** `SampleCleaner` đi theo khóa ngoại của mô hình EF (bắt buộc → xóa theo, tùy chọn → bỏ liên kết) nên thêm bảng mới không phải sửa. Thêm loại chứng từ mới vào `DocType` thì khai báo trong `SampleCleaner.DocTypes` (`SampleCleanerTests` sẽ báo nếu quên).
- Kiểm thử: `SampleCleanerTests`; CI chạy `tests/e2e/sample-cycle.sh` (gỡ rồi nạp lại trên SQL Server). Không chạy script này trên hệ thống thật.

## 36. Email gửi nhà cung cấp

- **Gửi gì:** thư mời báo giá (phát hành RFQ, người mua cũng gửi lại được từng NCC), nhắc hạn nộp, gia hạn, thu hồi, hủy, kết quả (NCC trúng nhận kèm mặt hàng được giao, NCC không trúng nhận thư cảm ơn, không nêu tên NCC khác; chuyển phần còn lại chỉ báo NCC vừa được giao thêm), đơn hàng mới / điều chỉnh / hủy (chỉ khi đơn đã gửi NCC), yêu cầu báo giá chỉ định. Nội dung thư bằng tiếng Việt.
- **Gửi tới:** email liên hệ của NCC và email các tài khoản cổng đang hoạt động đã được xác nhận, bỏ trùng, bỏ địa chỉ sai. NCC không có email nào thì ghi một dòng "Không gửi" để người mua biết và liên hệ cách khác.
- **Bật / tắt:** Thiết lập → Email: cần bật **Gửi email thông báo** (máy chủ SMTP) và **Gửi email cho nhà cung cấp**. Tắt thì thư vẫn được ghi, trạng thái **Không gửi**, không có thư nào đi.
- **Hàng đợi** (bảng `VendorEmails`, `VendorMailService`): thư xếp hàng rồi tiến trình nền gửi mỗi chu kỳ `Notifications:IntervalMinutes`, thử lại tối đa 3 lần, quá 3 ngày chưa gửi được thì **Lỗi**. Nhật ký ở menu **Email gửi NCC** (lọc theo trạng thái, loại, NCC; xem nội dung; **Gửi lại** thư lỗi / không gửi) và ở khung **Email gửi NCC** trên trang RFQ, đơn hàng, chỉ định thầu.
- **Nhắc hạn:** Thiết lập → Cảnh báo → "Nhắc NCC nộp báo giá" (mặc định 2 ngày trước hạn); mỗi NCC một thư cho mỗi hạn nộp, gia hạn thì nhắc lại.
- **Lỗi không chặn nghiệp vụ:** xếp thư lỗi chỉ ghi nhật ký máy chủ, phát hành RFQ / gửi đơn vẫn thành công.
- Kiểm thử: `VendorMailTests`, `SmtpDeliveryTests` (gửi thật qua một máy chủ SMTP tối giản trong bộ test, gồm tiếng Việt và tệp đính kèm).
- **Giới hạn:** chưa có ngôn ngữ riêng cho từng NCC (thư tiếng Việt); thư không có tệp đính kèm; email trả lời không được xử lý (NCC phản hồi trên cổng).

## 37. Báo cáo gửi email theo lịch

- **Đăng ký:** Báo cáo → **Báo cáo gửi email**, hoặc nút **Gửi email định kỳ** ở màn hình một báo cáo chuẩn. Chọn báo cáo, tần suất (ngày / tuần / tháng, ngày 1–28), giờ, kỳ số liệu (7 / 30 ngày, tuần trước, tháng trước, từ đầu tháng / năm), phòng ban, có đính kèm Excel không. Quản trị xem mọi đăng ký; mỗi người sửa, tắt, xóa và **Gửi thử** đăng ký của mình.
- **Quyền:** báo cáo dựng đúng bằng quyền của người đăng ký: vai trò được xem báo cáo, chức năng Báo cáo chưa bị tắt ở phân quyền, thuộc pháp nhân đã đăng ký (đăng ký "tất cả pháp nhân" chỉ cho người cấp tập đoàn). Người đã nghỉ hoặc mất quyền thì thư không gửi và đăng ký ghi lý do.
- **Lịch** (`ReportSchedule`): chỉ xét thời điểm gửi gần nhất; máy chủ tắt qua nhiều kỳ thì gửi **một** thư, không bù. Đăng ký mới hoặc bật lại không gửi bù kỳ đã qua. Lỗi liên tiếp 5 lần thì tự tạm dừng; sửa hoặc bật lại để chạy tiếp.
- **Nội dung:** chỉ tiêu và 10 dòng đầu của bảng đầu tiên trong thân thư, đủ số liệu ở tệp Excel đính kèm, kèm liên kết mở báo cáo trên web.
- Chạy cùng tiến trình nền của thông báo, nên `Notifications:BackgroundEnabled=false` thì không gửi.
- Kiểm thử: `ReportMailTests`.

## 38. Tìm kiếm toàn cục

- Ô tìm ở đầu menu: từ 2 ký tự gợi ý tối đa 4 kết quả mỗi loại; Enter mở **trang kết quả** (`/Search?q=`, 25 kết quả mỗi loại, liên kết sang danh sách đã lọc). Gõ đúng một số chứng từ rồi Enter thì mở thẳng chứng từ đó.
- **Tìm được:** đề nghị mua hàng, đơn mua hàng (theo số hoặc tên NCC), RFQ, chỉ định thầu, gói thầu, gói mua sắm, hợp đồng, hóa đơn (số nội bộ và số hóa đơn), thanh toán, nhà cung cấp (tên, mã, mã số thuế, email), hàng hóa (mã, tên; **mã vạch phải khớp đúng**).
- **Quyền** (`GlobalSearchService`): mỗi loại chỉ hiện cho vai trò được xem chức năng đó và chưa bị tắt ở Thiết lập phân quyền; đề nghị mua hàng theo đúng quy tắc danh sách (mua hàng / Giám đốc thấy tất cả, trưởng bộ phận thấy phòng mình và của mình, còn lại chỉ của mình); chứng từ theo pháp nhân đang làm việc. Người nhà cung cấp không dùng được.
- Kiểm thử: `SearchTests`.
- **Giới hạn:** không tìm trong nội dung dòng hàng, tệp đính kèm hay nhật ký; tìm bằng so khớp chuỗi con, không bỏ dấu tiếng Việt khi gõ.

## 39. Ảnh hàng nhận trên điện thoại

- Màn hình **Nhận hàng** của ứng dụng có phần **Ảnh hàng nhận**: chụp hoặc chọn tối đa 6 ảnh (tự thu nhỏ còn 1600 px, chất lượng 80). Ảnh gửi lên ngay sau khi lập phiếu nhận; ảnh nào lỗi mạng được báo số ảnh thiếu để đính kèm lại trên web.
- **API:** `POST /api/mobile/receiving/receipts/{số phiếu}/photos` (multipart, một ảnh mỗi lần, tối đa 8 MB và 8 ảnh mỗi phiếu). Máy chủ nhận dạng JPEG / PNG theo nội dung, không tin tên tệp. Chỉ người lập phiếu (hoặc Quản trị) thêm được, trong 48 giờ.
- **Lưu ở đâu:** tệp đính kèm của **đơn hàng** với ghi chú "Ảnh nhận hàng GRN-…"; hiện thành dải ảnh nhỏ ở trang phiếu nhận hàng và ở khung tệp đính kèm của đơn.
- Kiểm thử: `ReceiptPhotoTests`, `mobile/test/receiving_test.dart`.
- **Giới hạn:** đã kiểm thử bằng giả lập camera và đường tải lên; việc mở camera thật trên điện thoại cần thử trên thiết bị.

## 40. Kho nhiều điểm, chuyển kho và kiểm kê

- **Kho** (menu Nguồn cung → **Kho & kiểm kê**): mỗi pháp nhân có một **kho mặc định** (tự tạo "Kho chính") và thêm được các kho khác (mã duy nhất trong pháp nhân). Tồn đầu kỳ, dòng nhận hàng / xuất kho không ghi kho đều thuộc kho mặc định; đổi kho mặc định thì các dòng này được ghi cố định vào kho cũ nên tồn từng kho không xê dịch. Không ngừng dùng được kho còn hàng, kho mặc định hoặc kho đang kiểm kê.
- **Tồn theo kho** (`WarehouseStock`): đầu kỳ (kho mặc định) + nhập (số đạt, kho của phiếu nhận) − trả NCC (kho của phiếu nhận) − xuất + điều chỉnh + chuyển đến − chuyển đi. **Tổng các kho luôn bằng tồn toàn công ty**, nên điểm đặt hàng lại và đề nghị bổ sung không đổi. Chỉ mặt hàng đang theo dõi tồn kho.
- **Nhận hàng, xuất kho:** chọn kho khi công ty có từ hai kho (web và điện thoại); xuất kho và điều chỉnh không vượt tồn của kho đã chọn.
- **Chuyển kho:** phiếu `CK-…`, chọn kho đi, kho đến, nhiều mặt hàng; không vượt tồn kho đi; ghi một cặp phát sinh chuyển đi / chuyển đến.
- **Kiểm kê** (`StocktakesController`, số `KK-…`): chụp tồn hệ thống của kho → đếm (nhập số hoặc quét mã vạch bằng máy quét gõ phím, mỗi lần quét cộng 1; **không hiện tồn hệ thống khi đếm**) → gửi. Số đếm khớp hết thì hoàn tất ngay; có chênh lệch thì **Giám đốc / Quản trị duyệt**, khi duyệt ghi điều chỉnh = số đếm − tồn lúc chụp vào kho (dòng chưa đếm bỏ qua). Điều chỉnh làm tồn âm (do đã xuất hàng sau khi chụp) bị chặn; Giám đốc có thể trả lại đếm lại. Mỗi kho một đợt đang mở. Giá trị chênh lệch tính ước tính theo giá tham khảo. Giám đốc nhận thông báo khi có đợt chờ duyệt.
- **Dữ liệu:** bảng `Warehouses`, `StockTransfers(+Lines)`, `Stocktakes(+Lines)`; thêm `WarehouseId` ở `StockMovements` và `GoodsReceipts`; `DocType.Stocktake` có nhật ký riêng.
- Kiểm thử: `WarehouseTests`, `tests/e2e/ops.js`.
- **Giới hạn:** kiểm kê đếm trên web (máy quét mã vạch gõ phím hoặc trình duyệt trên điện thoại); ứng dụng điện thoại cũng đếm được (mục 43). Trả hàng NCC ghi kho xuất trả (mục 42). Không có vị trí / kệ bên trong kho, lô, hạn dùng theo kho.

- **Ký duyệt:** Giám đốc duyệt / trả lại đợt kiểm kê phải nhập lại mật khẩu ký như các chứng từ khác (chữ ký gắn mã băm số hệ thống và số đếm).

## 41. Hủy phiếu nhận hàng nhập sai

- Mở phiếu nhận → nhập lý do → **Hủy phiếu nhận** (người mua hàng / quản trị). Số đã nhận của đơn, tồn kho, trạng thái đơn / đề nghị / gói được trả lại; phiếu kiểm tra chất lượng chưa làm của lô bị xóa.
- Phiếu **không bị xóa**: đánh dấu đã hủy, vẫn xem được ở cuối danh sách **Giao nhận hàng**; số phiếu không dùng lại. Mọi báo cáo, API và tính toán bỏ qua phiếu đã hủy.
- **Không hủy được** khi: đã có phiếu trả hàng / khiếu nại từ phiếu này, kiểm tra chất lượng đã có kết quả, hóa đơn đã lập vượt số còn lại (từ chối hóa đơn trước), hàng đã xuất / chuyển khỏi kho, hoặc kho đang / đã kiểm kê mặt hàng đó sau khi nhận.
- Ảnh hàng nhận vẫn nằm trong tệp đính kèm của đơn.

## 42. Kho xuất trả hàng và email nhà cung cấp bằng tiếng Anh

- Phiếu trả hàng ghi **kho xuất trả**: theo phiếu nhận đã chọn; không chọn phiếu thì theo ô **Kho xuất trả**, hoặc kho duy nhất đã nhận hàng của đơn. Đơn nhận ở nhiều kho bắt buộc chỉ rõ. Xác nhận trả bị chặn nếu kho không đủ tồn.
- Nhà cung cấp → sửa hồ sơ → **Ngôn ngữ email**: chọn English thì thư mời báo giá, nhắc hạn, kết quả, đơn hàng… gửi bằng tiếng Anh (chỉ câu chữ của hệ thống; tên hàng, yêu cầu, lý do do người dùng nhập giữ nguyên). Thư đã xếp hàng trước khi đổi không đổi lại.

## 43. Kiểm kê trên điện thoại

- Ứng dụng → menu tài khoản → **Kiểm kê kho** (người mua hàng / quản trị): mở đợt cho một kho, quét mã vạch / mã hàng (mỗi lần cộng 1) hoặc gõ số, **Lưu số đếm**, **Hoàn tất và gửi duyệt**. Quét hàng đang theo dõi mà chưa có trong danh sách sẽ thêm vào đợt.
- Vẫn đếm mù (máy chủ không gửi tồn hệ thống). Giám đốc duyệt trên web, có ký mật khẩu.
- Cần mạng khi mở và gửi. Số đang gõ được lưu ngay trên máy: thoát màn hình hay mất mạng rồi mở lại sẽ khôi phục (mục 47).

## 44. Thông báo đẩy cho ứng dụng điện thoại

Mặc định **tắt**. Để bật cần một dự án Firebase của đơn vị:

1. Tạo dự án Firebase, thêm ứng dụng Android với mã gói `vn.eprocurement.eprocurement_mobile`.
2. Lấy `projectId`, `appId` (mobilesdk_app_id), `apiKey`, `senderId` (project number). Tạo **khóa tài khoản dịch vụ** (JSON) có quyền gửi FCM; đặt tệp trên máy chủ, gắn vào container chỉ đọc, **không** đưa vào mã nguồn.
3. Đặt biến `EPROC_PUSH_PROJECT_ID`, `EPROC_PUSH_APP_ID`, `EPROC_PUSH_API_KEY`, `EPROC_PUSH_SENDER_ID`, `EPROC_PUSH_SERVICE_ACCOUNT` (đường dẫn trong container) rồi khởi động lại. Thiếu một trong năm thì tính năng tắt.

- Ứng dụng tự đăng ký sau khi đăng nhập (xin quyền thông báo). Đăng xuất hoặc thu hồi thiết bị thì ngừng gửi.
- Tin đẩy **chỉ chứa mã thông báo** (không tiêu đề, không nội dung). Ứng dụng nhận tin, kể cả khi đang đóng, rồi tự lấy thông báo từ máy chủ: hiện thông báo trên máy theo tùy chọn nhóm và giờ yên lặng, bấm vào mở đúng hồ sơ, không hiện trùng với lần kiểm tra định kỳ.
- Gửi **ngay** khi thông báo được tạo từ một thao tác (duyệt, trình, xuất kho…), khoảng 1 giây sau. Thông báo do tiến trình nền tạo (nhắc hạn, chuyển cấp) và tin gửi lỗi tạm thời được gửi ở vòng quét kế tiếp (`Notifications:IntervalMinutes`, mặc định 30 phút). Chỉ thông báo tạo trong một giờ gần nhất được đẩy.
- **Giới hạn:** chưa thử với dự án Firebase và điện thoại thật; chỉ Android.

## 45. Yêu cầu cấp phát từ kho

- Menu **Kế hoạch & yêu cầu → Yêu cầu cấp phát từ kho** (mọi người dùng): chọn kho, nhập số lượng cho các mặt hàng đang theo dõi tồn (thấy tồn hiện có), ngày cần, mục đích → **Gửi yêu cầu**.
- **Trưởng bộ phận** (người duyệt cùng phòng ban), Giám đốc hoặc quản trị duyệt / từ chối, có ký mật khẩu; không tự duyệt phiếu của mình. Phiếu chờ duyệt hiện ở **Chờ tôi duyệt**. Giám đốc / quản trị tự lập thì phiếu được duyệt luôn.
- Bộ phận mua hàng / kho mở phiếu đã duyệt, sửa **SL xuất** nếu kho thiếu (được xuất ít hơn số xin) → **Xuất kho**: ghi xuất kho cho phòng ban, đúng kho, không cho âm tồn. Cột **Lô xuất** chọn lô (mục 46).
- Người lập hoặc mua hàng hủy được khi phiếu chưa xuất. Người dùng thường chỉ thấy phiếu của mình; người duyệt thấy phiếu của phòng mình.
- Xuất kho trực tiếp ở trang **Tồn kho** vẫn dùng được cho trường hợp không cần phiếu.

## 46. Hàng sắp hết hạn dùng (theo lô)

- **Tồn kho → Hàng sắp hết hạn**: các lô còn trong từng kho có hạn dùng trong N ngày (mặc định 60) hoặc đã hết hạn.
- Xuất kho, cấp phát và chuyển kho **ghi lô**: mặc định hệ thống tự chia theo hạn dùng (hết hạn trước ra trước, bỏ qua lô đã hết hạn khi xuất dùng); có thể chọn đích danh một lô, hoặc **Không ghi lô**. Chuyển kho mang theo số lô và hạn dùng sang kho đến. Nếu lấy hàng khác lô hệ thống gợi ý thì phải chọn đúng lô đã lấy, nếu không số theo lô sẽ sai.
- Phần ra không ghi lô (chứng từ trước khi có tính năng này, trả NCC, điều chỉnh kiểm kê, chọn «Không ghi lô») được **ước tính** là lấy từ lô hết hạn trước; hàng nhập không ghi lô lẫn hạn dùng coi như ra sau cùng.
- Nhắc tự động cho bộ phận mua hàng: **Thiết lập → Cảnh báo → Lô hàng sắp hết hạn dùng** (mặc định 30 ngày trước hạn; nhắc một lần khi sắp hết và một lần khi đã hết).

## 47. Chuyển kho và lưu nháp kiểm kê trên điện thoại

- Màn **Kiểm kê kho** có nút **Chuyển kho** (khi có từ hai kho): chọn kho đi / đến, quét mã hàng (mỗi lần cộng 1, camera đọc lại cùng mã trong 2 giây chỉ tính một lần), sửa số, **Lập phiếu chuyển kho**. Dùng cùng quy tắc với web (không vượt tồn kho đi).
- Số đếm kiểm kê đang gõ được lưu trên máy sau mỗi thay đổi và tự khôi phục khi mở lại; lưu / gửi thành công thì xóa bản nháp.

## 48. Giá trị tồn kho và báo cáo tiêu hao theo phòng ban

- **Giá trị tồn** tính theo **bình quân gia quyền di động** cho từng mặt hàng trong mỗi pháp nhân (không tách theo kho; chuyển kho không đổi giá trị):
  - nhập kho theo đơn giá trên PO (trước VAT, VND);
  - tồn đầu kỳ theo **Đơn giá tồn đầu kỳ** nhập ở chính sách tồn kho của mặt hàng; để trống thì lấy giá tham khảo;
  - xuất kho, trả nhà cung cấp và điều chỉnh kiểm kê tính theo đơn giá bình quân tại thời điểm phát sinh; trong cùng ngày, nhập được tính trước xuất.
- Trang **Tồn kho** có ô tổng giá trị tồn và cột **Giá trị tồn** (rê chuột xem đơn giá bình quân); xuất Excel có thêm đơn giá bình quân và giá trị. Trang từng mặt hàng ghi giá trị và đơn giá bình quân.
- **Báo cáo → Xuất kho & tiêu hao theo phòng ban**: giá trị xuất cho từng phòng ban trong kỳ (lọc phòng ban gồm đơn vị cấp dưới, lọc nhóm hàng), mặt hàng tiêu hao nhiều nhất, chi tiết phòng ban × mặt hàng, giá trị tồn hiện tại theo nhóm hàng. Đặt gửi email định kỳ được như các báo cáo khác.
- **Giới hạn:** giá trị tính lại mỗi lần xem từ toàn bộ chứng từ (không lưu sổ giá vốn), không khóa sổ theo kỳ; sửa ngày hoặc hủy chứng từ cũ sẽ làm đổi giá vốn của các lần xuất sau đó. Xuất kho trước ngày bắt đầu theo dõi của mặt hàng không được tính. Báo cáo tự dựng chưa có nguồn dữ liệu tồn kho.

## 49. Điểm đặt hàng lại theo từng kho

- Trang mặt hàng → **Điểm đặt hàng lại theo kho** (khi có từ hai kho): đặt điểm và mức cần bù tới cho từng kho (để trống mức bù: 2 lần điểm đặt). Mức chung toàn công ty vẫn hoạt động như cũ.
- **Tồn kho → Kho thiếu hàng**: kho có tồn ≤ điểm riêng. Hệ thống gợi ý chuyển từ kho đang dư (giữ lại đủ mức của kho đó), trừ hàng đang về, phần còn lại mới đề xuất mua. Bấm gợi ý để mở phiếu chuyển điền sẵn, hoặc lập đề nghị mua nháp.
- Bộ phận mua hàng được nhắc mỗi tuần một lần cho mỗi kho thiếu (cùng công tắc với cảnh báo «đặt hàng bổ sung»).
- **Giới hạn:** đơn hàng không ghi kho đến nên «đang về» tính chung toàn công ty. Một mặt hàng vừa thiếu theo mức chung vừa thiếu theo kho sẽ hiện ở cả hai trang; chỉ lập đề nghị mua ở một nơi.

## 50. Yêu cầu cấp phát trên điện thoại

- Menu tài khoản → **Yêu cầu cấp phát**: lập phiếu (tìm hàng, thấy tồn của kho), theo dõi, hủy khi chưa xuất. Trưởng bộ phận / Giám đốc duyệt ở thẻ **Chờ duyệt**, ký như các hồ sơ khác; bấm thông báo mở đúng phiếu. Xuất kho vẫn làm trên web.

## 51. Kiểm tra chữ ký số của hóa đơn điện tử XML

- Khi nhập hóa đơn từ XML, hệ thống kiểm tra chữ ký số của người bán:
  - **Không hợp lệ** (tệp bị sửa sau khi ký, hoặc chữ ký không phủ phần dữ liệu hóa đơn): không cho nhập XML, yêu cầu NCC gửi lại tệp gốc;
  - **Nguyên vẹn nhưng chưa xác nhận đủ chứng thư** (chưa cấu hình CA, CA lạ, MST trong chứng thư khác người bán, chứng thư ngoài hạn lúc ký): cảnh báo, vẫn nhập được;
  - **Hợp lệ**: đúng chữ ký, đúng MST, chứng thư dẫn tới CA tin cậy;
  - không có chữ ký hoặc không kiểm được: cảnh báo.
- Kết quả ghi vào nhật ký của hóa đơn. CA tin cậy dùng chung với mục ký số CA; cần tải lên chứng thư gốc của các nhà cung cấp chữ ký số (Viettel-CA, VNPT-CA, …) thì mới ra kết quả «hợp lệ».
- Số liệu chỉ được đọc trong phần `DLHDon`.
- **Giới hạn:** không tra cứu chứng thư bị thu hồi (CRL / OCSP); thời điểm ký lấy theo lời khai trong tệp; không kiểm chữ ký của cơ quan thuế; chưa thử với hóa đơn thật của các nhà cung cấp dịch vụ. Không thay cho việc tra cứu hóa đơn trên cổng của cơ quan thuế. Hóa đơn nhập tay kèm tệp XML không được kiểm.

## 52. Kho nhận trên đơn hàng

- Đơn hàng có ô **Kho nhận** (khi có từ hai kho): chọn khi lập / sửa nháp, hoặc đổi ở trang chi tiết đơn khi chưa nhận đủ. Phiếu nhận (web và điện thoại) mặc định vào kho này.
- **Kho thiếu hàng** tính hàng đang về theo kho: đơn ghi kho nào bù cho kho đó trước; đơn chưa chỉ định kho dùng chung như trước.

## 53. Kiểm kê và trả hàng theo lô

- Mở đợt kiểm kê: mặt hàng có lô được tách mỗi lô một dòng (kèm một dòng hàng không ghi lô nếu có). Chênh lệch được ghi điều chỉnh đúng lô; kiểm thừa ở lô nào thì lô đó tăng. Trên điện thoại, dòng hiển thị số lô và hạn dùng; quét mã vạch cộng vào dòng đầu tiên của mặt hàng, nên mặt hàng nhiều lô nên nhập số tay.
- Phiếu trả NCC có cột **Lô** (trả theo phiếu nhận thì chọn sẵn lô đã nhận); khi NCC xác nhận, lô đó giảm ở kho xuất trả.

## 54. Khóa sổ kho theo tháng

- **Tồn kho → Khóa sổ kho** (Kế toán, Giám đốc, quản trị): chọn ngày cuối tháng đã kết thúc → **Khóa sổ**. Hệ thống chốt số lượng, đơn giá bình quân và giá trị từng mặt hàng tại ngày đó (xem / in bảng tồn khi khóa sổ).
- Sau khi khóa, không ghi được xuất kho, nhập kho (phiếu nhận), chuyển kho, điều chỉnh kiểm kê, hủy phiếu nhận, xác nhận trả hàng hay sửa tồn đầu kỳ **có ngày trong kỳ đã khóa** – kể cả qua ứng dụng điện thoại (báo lỗi 409). Chứng từ ngày sau kỳ khóa vẫn bình thường.
- Cần sửa: Giám đốc / quản trị **Mở lại** kỳ gần nhất (bắt buộc ghi lý do); số đã chốt vẫn giữ để đối chiếu, khóa lại sẽ chốt số mới.
- Phiếu nhận lưu **đơn giá lúc nhận**; điều chỉnh giá đơn hàng về sau không đổi giá vốn đã ghi. Phiếu nhận cũ được điền theo đơn giá PO tại lúc nâng cấp.
- Nạp / gỡ dữ liệu mẫu không bị khóa sổ chặn.

## 55. Xuất kho theo phiếu trên điện thoại

- Menu tài khoản → **Xuất kho theo phiếu** (mua hàng / quản trị): các phiếu cấp phát đã duyệt; mở phiếu, sửa số xuất (mặc định không quá tồn), chọn lô hoặc để tự chia theo hạn dùng → **Xuất kho**. Quy tắc giống web.

## 56. Báo cáo: nguồn dữ liệu tồn kho và tiếng Anh

- **Báo cáo tự dựng** có thêm hai nguồn: **Xuất kho, điều chỉnh, chuyển kho** (mỗi phát sinh kho, kèm kho, lô, phòng ban, chứng từ) và **Tồn kho khi khóa sổ** (số lượng, đơn giá bình quân, giá trị đã chốt từng kỳ). Giá vốn từng lần xuất không có trong nguồn tự dựng (tính bằng bình quân di động); dùng báo cáo «Xuất kho & tiêu hao theo phòng ban» để xem tiền.
- Chọn **EN** thì báo cáo cố định (trang, Excel) hiện tiếng Anh: tiêu đề, chỉ số, cột, và các ô chữ có trong từ điển. Tên NCC, số chứng từ giữ nguyên; câu ghép có số (vd. «12 theo phiếu cấp phát») còn tiếng Việt. Báo cáo gửi email định kỳ vẫn bằng tiếng Việt.

## 57. Bút toán kho cho kế toán

- **Tài chính → Xuất bút toán kế toán** có thêm phát sinh kho, theo giá vốn bình quân:
  - xuất cho phòng ban: Nợ chi phí (mặc định 642; đặt riêng từng phòng ban «TÊN PHÒNG BAN=TÀI KHOẢN», ví dụ Phân xưởng 1=6272) / Có tài khoản hàng (theo nhóm hàng như hóa đơn);
  - kiểm kê thiếu: Nợ 1381 / Có hàng; kiểm kê thừa: Nợ hàng / Có 3381.
  Gộp theo ngày, chứng từ (số phiếu cấp phát / kiểm kê), phòng ban và cặp tài khoản.
- Hàng nhập kho đã được ghi qua hóa đơn (Nợ hàng / Có 331) nên không lập lại từ phiếu nhận; chuyển kho không có bút toán (cùng tài khoản).
- **Chỉ xuất phát sinh đã nằm trong kỳ khóa sổ** (giá vốn đã chốt); phần chưa khóa được báo số lượng để khóa sổ rồi xuất đợt sau. Mỗi phát sinh chỉ xuất một lần; đánh dấu đã xuất không bị khóa sổ chặn.
- **Giới hạn:** chưa có bút toán giá vốn hàng trả NCC (đã nằm trong hóa đơn ghi có); kế toán trưởng cần xác nhận tài khoản trước khi dùng.

## 58. Phiếu cấp phát tính vào ngân sách phòng ban

- Bật bằng `Procurement__StockIssuesUseBudget=true` (mặc định tắt). Khi bật:
  - hàng đã xuất cho phòng ban (giá vốn) cộng vào **đã dùng** của ngân sách phòng ban × nhóm hàng; phiếu cấp phát đã duyệt chưa xuất vào **giữ chỗ**, phiếu chờ duyệt vào **chờ duyệt** (theo đơn giá bình quân hiện tại);
  - duyệt phiếu cấp phát kiểm tra ngân sách theo chế độ `BudgetControl` như duyệt đề nghị (Warn: phải ghi ý kiến; Block: không duyệt được); trang phiếu hiện cảnh báo.
- Chỉ bật khi việc mua bổ sung tồn kho do bộ phận mua hàng / kho lập đề nghị bằng ngân sách riêng; nếu phòng ban vừa mua bằng ngân sách của mình vừa xin cấp phát, chi phí bị tính hai lần.

## 59. Mã vạch GS1 có số lô và hạn dùng

- Ứng dụng đọc mã GS1-128 / GS1 DataMatrix (GTIN 01, số lô 10, hạn dùng 17, serial 21; cả dạng có ngoặc in trên nhãn). GTIN-14 khớp mã vạch EAN-13 của mặt hàng.
- **Nhận hàng**: quét là cộng số và tự điền số lô, hạn dùng của dòng; quét lô khác lô đã ghi trên dòng thì báo lập phiếu nhận riêng. **Kiểm kê**: cộng vào đúng dòng lô; lô chưa có trong đợt được thêm. Tra mã khi chuyển kho, cấp phát cũng nhận mã GS1.
- **Giới hạn:** chưa đọc các mục khác (số lượng 30/37, khối lượng…); hạn dùng ghi ngày 00 được hiểu là cuối tháng.

## 60. Báo cáo định kỳ và cổng nhà cung cấp theo ngôn ngữ

- Đăng ký **Báo cáo gửi email** có ô **Ngôn ngữ thư** (Tiếng Việt / English): tiêu đề, nội dung, tệp Excel theo ngôn ngữ đã chọn (phần dịch giống báo cáo trên web).
- Cổng nhà cung cấp: NCC đặt **Ngôn ngữ email = English** thì lần đăng nhập đầu trên một máy hiển thị tiếng Anh (người dùng vẫn đổi được bằng nút VI / EN; lựa chọn đó được giữ).

## 61. Ứng dụng điện thoại khi mất mạng

- Lập phiếu nhận, lưu / gửi kiểm kê, chuyển kho, lập / hủy phiếu cấp phát, xuất kho theo phiếu khi mất mạng: thao tác được **giữ trên máy** và tự gửi khi có mạng (khi mở lại ứng dụng, mỗi lần kiểm tra thông báo, khi hết ngoại tuyến). Dải **Chờ gửi** cho biết số thao tác đang chờ / bị từ chối; bấm để xem, **Gửi ngay**.
- Mỗi thao tác mang một mã định danh; máy chủ nhớ kết quả 30 ngày nên gửi lại nhiều lần cũng chỉ tạo một chứng từ.
- Máy chủ từ chối khi gửi lại (đã có người xử lý, hết hàng…): thao tác chuyển sang **Bị từ chối** kèm lý do để người dùng làm lại. Đăng xuất khi còn thao tác chờ: các thao tác đó chuyển sang bị từ chối (không gửi dưới tài khoản khác).
- **Giới hạn:** ảnh hàng nhận không được giữ khi mất mạng; duyệt hồ sơ (cần ký) vẫn phải có mạng; danh sách và chi tiết khi mất mạng là dữ liệu đã tải gần nhất.

## 62. Hóa đơn XML gửi trên cổng và khi nhập tay

- Trên **cổng nhà cung cấp** (Đơn hàng → Gửi hóa đơn), NCC đính kèm tệp **XML hóa đơn điện tử** và **để trống số hóa đơn**: hệ thống đọc số, ký hiệu, ngày, thuế và ghép dòng hàng với đơn. Tệp không ghép được dòng nào thì báo NCC nhập tay.
- Khi đã nhập số liệu (NCC trên cổng hoặc kế toán ở **Hóa đơn → Tạo**) mà vẫn đính kèm XML: số, ký hiệu, ngày, tiền hàng (lệch tối đa 2 đ mỗi dòng) và thuế GTGT phải khớp tệp, không khớp thì không lưu và nêu chỗ lệch. Bỏ trống thuế thì lấy thuế trong tệp.
- Trước khi nhận, hệ thống kiểm **chữ ký số**: tệp bị sửa sau khi ký, MST người bán khác MST nhà cung cấp, hoặc hóa đơn ngoại tệ → từ chối. Tệp không có chữ ký hoặc chứng thư chưa nằm trong danh sách CA tin cậy vẫn nhận, nhưng trang hóa đơn ghi rõ tình trạng (**Chữ ký số**: Hợp lệ / Nguyên vẹn, chưa xác nhận đủ chứng thư / Không có chữ ký) để kế toán xem trước khi duyệt.
- **Giới hạn:** chỉ đọc định dạng XML theo Thông tư 78 (gốc `HDon`/`DLHDon`); không tra cứu hóa đơn trên cổng cơ quan thuế; hóa đơn điều chỉnh giá vẫn phải nhập số liệu tay.

## 63. Tra cứu thu hồi chứng thư số (CRL / OCSP)

- Mặc định tắt. Bật bằng biến môi trường `Procurement__CheckCertificateRevocation=true` (cần máy chủ ra được Internet tới máy chủ CRL/OCSP của CA, mỗi lần chờ tối đa 10 giây).
- Khi bật: chứng thư người bán **đã bị thu hồi** → hóa đơn XML bị từ chối; **không tra cứu được** (mất mạng, CA không trả lời) → chữ ký chỉ ở mức "chưa xác nhận đủ chứng thư" kèm ghi chú, không chặn. Áp dụng cho hóa đơn XML và chữ ký CA trên hồ sơ duyệt.
- **Giới hạn:** chỉ tra chứng thư trung gian và người ký (không tra CA gốc); kết quả phụ thuộc bộ nhớ đệm CRL của hệ điều hành.

## 64. Báo cáo tồn kho: ABC và hàng chậm luân chuyển

- **Báo cáo → Tồn kho: ABC và hàng chậm luân chuyển**: giá trị tồn hiện tại, tồn quá 90 ngày không xuất, tồn chết (trên 365 ngày hoặc chưa từng xuất), vòng quay tồn kho năm hóa.
- Nhóm **A/B/C** theo giá trị tiêu hao (xuất kho theo giá vốn) trong kỳ lọc: A chiếm 80% đầu, B 15% tiếp theo, C còn lại (kể cả hàng không tiêu hao). Danh sách hàng chậm (tối đa 200 dòng) kèm số ngày không xuất và số ngày đủ dùng.
- Mặt hàng mới bắt đầu theo dõi tồn chưa đủ 90 ngày được xếp **Mới theo dõi**, không tính là hàng chậm.
- **Giới hạn:** tính trên toàn công ty (chưa tách từng kho); tiêu hao chỉ gồm phiếu xuất, không gồm trả NCC hay điều chỉnh kiểm kê.

## 65. Ô tồn kho trên bảng điều khiển

- **Tùy chỉnh bảng điều khiển → Thêm ô** có thêm: **Giá trị tồn kho**, **Kho thiếu hàng** (kho × mặt hàng dưới điểm đặt hàng lại), **Lô sắp hết hạn (30 ngày)**, **Phiếu cấp phát chờ xuất**. Mỗi ô bấm vào mở trang tương ứng.
- Chỉ người có quyền xem báo cáo (kế toán, người mua, giám đốc, quản trị) thêm được; không tự thêm vào bố cục mặc định.
- Trang tổng quan của ứng dụng điện thoại hiện luôn bốn số này cho các vai trò trên (cùng cách tính).

## 66. Hóa đơn XML thay thế và điều chỉnh

- Hệ thống đọc phần **thông tin hóa đơn liên quan** (`TTHDLQuan`) trong tệp XML theo Thông tư 78: tính chất 1 = thay thế, 2 = điều chỉnh, kèm ký hiệu / số / ngày hóa đơn gốc. Hóa đơn gốc được tìm theo cùng nhà cung cấp, cùng số (bỏ số 0 đầu), ký hiệu trùng hoặc có / không có số mẫu.
- **Thay thế**: hóa đơn mới được ghi nhận, hóa đơn gốc chuyển sang **Từ chối** kèm ghi chú "Bị thay thế bởi…", số đã xuất hóa đơn không bị tính hai lần. Nếu hóa đơn gốc đã đề nghị thanh toán hoặc đã thanh toán thì không tự thay thế (báo lỗi để xử lý tay). Không thấy hóa đơn gốc thì ghi nhận như hóa đơn thường kèm cảnh báo.
- **Điều chỉnh tăng**: thành hóa đơn điều chỉnh tăng (chỉ mang số tiền chênh lệch), theo quy tắc chênh lệch giá của đơn hàng như nhập tay.
- **Điều chỉnh giảm** (nhận biết qua số tiền âm): ở **Hóa đơn → Nhập từ file XML**, xác nhận sẽ mở phiếu **hóa đơn ghi có** đã điền số, ngày, tiền hàng, thuế và hóa đơn gốc để kế toán lưu. Trên cổng nhà cung cấp, tệp điều chỉnh giảm bị từ chối kèm hướng dẫn gửi cho kế toán.
- **Giới hạn:** điều chỉnh tăng / giảm được nhận biết theo dấu số tiền; nhà cung cấp hóa đơn điện tử ghi điều chỉnh giảm bằng số dương kèm ghi chú thì phải nhập tay ở Hóa đơn ghi có.

## 67. Đọc hóa đơn PDF / ảnh bằng AI (tùy chọn)

- Mặc định **tắt**. Bật bằng `Procurement__InvoiceReaderEnabled=true` và khóa API Anthropic: `Procurement__InvoiceReaderApiKey=...` hoặc biến `ANTHROPIC_API_KEY`. Mô hình mặc định `claude-opus-5-5` (đổi bằng `Procurement__InvoiceReaderModel`).
- Khi bật, trang **Hóa đơn → Nhận hóa đơn** có ô **Đọc hóa đơn PDF / ảnh**: chọn tệp PDF / JPG / PNG (tối đa 20 MB) → hệ thống điền sẵn ký hiệu, số, ngày, thuế và số lượng / đơn giá từng dòng (ghép theo tên hàng), liệt kê điểm cần xem lại (dòng không ghép được, MST người bán khác, tổng lệch). Người dùng kiểm tra rồi bấm **Ghi nhận & đối chiếu**; tệp được đính kèm vào hóa đơn.
- **Dữ liệu:** tệp hóa đơn được gửi ra dịch vụ của Anthropic để đọc. Chỉ bật khi công ty chấp nhận việc này; mỗi lần đọc có phí theo bảng giá API. Mỗi lần đọc được ghi vào nhật ký của đơn hàng.
- **Giới hạn:** kết quả có thể sai (ảnh mờ, hóa đơn nhiều trang, chữ viết tay) – luôn đối chiếu với bản gốc; không có kiểm tra chữ ký số như tệp XML; mở lại trang sau khi lưu lỗi thì phải đọc lại tệp.

## 68. Chi phí mua hàng (phân bổ vào giá vốn)

- Mở phiếu nhận → **Chi phí mua hàng**: chọn loại (vận chuyển, bảo hiểm, thuế nhập khẩu, phí hải quan / bốc xếp, khác), nhà cung cấp dịch vụ (trong danh mục hoặc ghi tên), số hóa đơn chi phí, ngày, số tiền trước VAT, thuế GTGT và cách phân bổ (**theo giá trị hàng** hoặc **theo số lượng**). Phần lẻ làm tròn dồn vào dòng lớn nhất.
- Số tiền trước VAT cộng vào giá trị tồn kho tại ngày chứng từ, nên **giá vốn bình quân** tăng cho các lần xuất sau. Hàng đã xuất hết trước ngày đó thì khoản này không vào tồn (kế toán đưa vào chi phí).
- **Xuất bút toán**: Nợ tài khoản hàng theo nhóm hàng của dòng / Có 331; thuế GTGT Nợ 1331 / Có 331. Ngày chứng từ nằm trong kỳ kho đã khóa sổ thì không lưu / hủy được.
- Hủy được khi chưa xuất bút toán. Phiếu nhận đã có chi phí mua hàng thì phải hủy chi phí trước khi hủy phiếu nhận. Danh sách ở **Hợp đồng & thanh toán → Chi phí mua hàng**.
- **Giới hạn:** chỉ phân bổ trong một phiếu nhận (chưa chia một hóa đơn vận chuyển cho nhiều phiếu nhận); mặt hàng không theo dõi tồn kho chỉ có bút toán, không có giá vốn.

## 69. Sổ tài sản cố định / công cụ dụng cụ

- Trên phiếu nhận, mỗi dòng hàng có nút **Ghi tăng tài sản**: tạo một tài sản cho mỗi đơn vị (tối đa 100 mỗi lần), nguyên giá = đơn giá nhập + chi phí mua hàng đã phân bổ, số serial lấy lần lượt từ phiếu nhận, phòng ban theo đề nghị mua hàng. Gợi ý loại: từ 30 triệu đồng là tài sản cố định (36 tháng), dưới mức đó là công cụ dụng cụ (12 tháng) – sửa được trước khi lưu. Cũng ghi tăng tay được ở **Tài sản & công cụ dụng cụ**.
- Trang tài sản: **Bàn giao** (người nhận / phòng ban / vị trí), **Thu hồi về kho**, **Báo hỏng**, **Sửa xong**, **Thanh lý** (ngày, giá trị thu hồi, lý do); mọi thao tác có lịch sử. Tài sản đang hỏng phải ghi sửa xong trước khi bàn giao.
- **Khấu hao / phân bổ đường thẳng theo tháng**: tính đủ tháng từ tháng bắt đầu khấu hao, tháng cuối lấy phần còn lại để tổng bằng nguyên giá; dừng trước tháng thanh lý. Báo cáo **Tài sản & khấu hao**: khấu hao trong kỳ, hao mòn lũy kế, giá trị còn lại theo phòng ban và theo loại.
- **Giới hạn:** chưa tạo bút toán khấu hao trong đợt xuất bút toán (kế toán lấy số từ báo cáo); khấu hao tính theo tháng, chưa theo ngày; chưa in nhãn / quét mã tài sản trên điện thoại.

## 70. Báo cáo tồn kho ABC theo từng kho

- Báo cáo **Tồn kho: ABC và hàng chậm luân chuyển** có thêm ô **Kho**: tồn theo kho đó × giá vốn bình quân của pháp nhân; xuất tính theo phiếu ghi kho đó (không ghi kho = kho mặc định).
- Ô **Tính cả kiểm kê thiếu và trả NCC**: hai loại này được tính là xuất (cả cho tiêu hao lẫn ngày xuất gần nhất); trả NCC tính theo giá vốn bình quân hiện tại.
- **Giới hạn:** giá vốn bình quân dùng chung cho cả pháp nhân, chưa tính riêng từng kho.

## 71. Kiểm tra trước khi mua (đề nghị trùng / không cần thiết)

- Trên form **đề nghị mua hàng**, khi chọn hàng trong danh mục, dưới dòng hiện cảnh báo nếu mặt hàng: đang có **đề nghị khác** chưa mua xong (chờ duyệt, đã duyệt, đang mua), có **đơn hàng còn chờ giao**, **kho còn hàng** (mặt hàng có theo dõi tồn), hoặc đang có **hợp đồng khung** hiệu lực (nên đặt theo hợp đồng ở Mua theo hợp đồng khung).
- Trang chi tiết đề nghị có thẻ **Kiểm tra trước khi mua** với cùng nội dung để người duyệt cân nhắc (ẩn khi đề nghị đã hoàn tất / hủy / từ chối; đề nghị đặt theo hợp đồng khung không cảnh báo nhu cầu).
- Người xem được đơn hàng (mua hàng, Giám đốc, kế toán) thấy số chứng từ, đơn giá hợp đồng và giá mua trước đây; người đề nghị / trưởng bộ phận chỉ thấy số lượng (không thấy số PR / PO khác, giá, tên NCC).
- **Thiết lập → Kiểm tra trước khi mua** (Quản trị; pháp nhân ghi đè được): khi gửi duyệt đề nghị có cảnh báo thì **chỉ cảnh báo** (mặc định), **bắt buộc ghi lý do** (ô lý do hiện trên form và trang đề nghị; lý do và nội dung cảnh báo được ghi vào nhật ký) hoặc **chặn gửi duyệt**; bật / tắt từng kiểm tra (đề nghị khác, đơn chưa giao, tồn kho, hợp đồng khung). Ứng dụng điện thoại gửi lý do qua trường `checkReason` của API.
- **Giới hạn:** chỉ xét dòng chọn từ danh mục hàng (hàng nhập tay không so được); màn hình lập đề nghị trên ứng dụng điện thoại chưa có ô lý do (bị chặn thì nhận thông báo, ghi lý do trên web).

## 72. Gợi ý giá trên đề nghị và đơn hàng

- Giá mua trước đây lấy từ dòng PO đã duyệt trở lên (không tính PO hủy): lần mua gần nhất (giá, ngày, NCC, số PO) và trong 12 tháng (trung bình theo số lượng, thấp nhất, cao nhất, số NCC).
- Form **đơn hàng**: khi chọn hàng, đổi đơn vị hoặc sửa đơn giá, hiện giá gần nhất (quy về đơn vị của dòng) và cảnh báo nếu đơn giá cao hơn lần mua gần nhất quá ngưỡng (mặc định **10%**, đổi ở **Thiết lập → Kiểm tra trước khi mua**). Khi trình duyệt có cảnh báo giá: chỉ cảnh báo / bắt buộc lý do / chặn theo thiết lập (đơn theo hợp đồng không xét).
- **Quy đổi đơn vị tính**: ở **Danh mục hàng → sửa mặt hàng**, ô **Quy đổi đơn vị tính** mỗi dòng `ĐƠN VỊ=HỆ SỐ` (ví dụ `Thùng=24` khi đơn vị gốc là Chai). Giá và số lượng ở đơn vị khác được quy về đơn vị gốc khi so; lần mua ở đơn vị chưa khai báo quy đổi được bỏ qua và ghi rõ số lần bỏ qua. Tắt quy đổi ở thiết lập thì chỉ so các lần mua cùng đơn vị gốc. Trang chi tiết PO (nháp / chờ duyệt / đã duyệt) có thẻ **Kiểm tra trước khi mua** với cảnh báo giá từng dòng để người duyệt xem.
- **Giới hạn:** so với giá trước VAT theo VND của dòng PO; quy đổi theo hệ số cố định của từng mặt hàng (không có quy đổi chung giữa các mặt hàng).

## 73. Báo cáo chi tiêu lẻ và cơ hội gom mua

- **Báo cáo → Chi tiêu lẻ và cơ hội gom mua** (theo kỳ, lọc phòng ban / nhóm hàng / NCC): chi tiêu lẻ = NCC nằm ngoài nhóm chiếm 80% chi tiêu; số đơn hàng nhỏ (dưới 20 triệu trước VAT); số NCC chỉ có một PO trong kỳ; ước tính tiết kiệm theo **tỷ lệ giả định** (mặc định 5%) khi gom về hợp đồng khung.
- Bảng **Nhóm hàng nên gom** kèm gợi ý: từ 5 PO và 3 NCC trở lên mà chưa có hợp đồng khung → gom NCC, lập hợp đồng khung; đã có hợp đồng khung nhưng hơn 30% mua ngoài hợp đồng → chuyển sang đặt theo hợp đồng; từ 5 đơn nhỏ → gom đơn theo kỳ. Bảng **Nhà cung cấp chi tiêu lẻ** (tối đa 200 NCC).
- Các ngưỡng (tỷ trọng NCC chủ lực 80%, đơn nhỏ dưới 20 triệu, tiết kiệm 5%, gợi ý gom từ 5 PO và 3 NCC, mua ngoài hợp đồng quá 30%, từ 5 đơn nhỏ) đổi ở **Thiết lập → Kiểm tra trước khi mua**.
- **Giới hạn:** nhóm hàng theo danh mục của dòng PO (hàng ngoài danh mục gộp chung một nhóm).

## 74. Giá đánh giá báo giá (tổng chi phí)

- Khi **lập RFQ**: chọn **Xếp hạng theo giá đánh giá (tổng chi phí)**, nhập **bảo hành yêu cầu (tháng)**, **quy đổi mỗi tháng bảo hành thiếu (% giá)** (mặc định lấy ở Thiết lập → Kiểm tra trước khi mua), **chi phí vốn năm (%)** (mặc định lấy ở Quy trình duyệt & nghiệm thu). Các tham số lưu trên RFQ nên mọi màn hình (so sánh, duyệt kết quả, biên bản, chia trúng) xếp hạng như nhau.
- NCC (trên cổng) hoặc người mua (nhập hộ) ghi bằng số: **được trả chậm (ngày)**, **bảo hành (tháng)**, **chi phí kèm theo trước VAT** (vận chuyển, lắp đặt…) và diễn giải. Thư mời ghi rõ cách so sánh khi RFQ chọn giá đánh giá.
- **Giá đánh giá** = giá chào gồm VAT + chi phí kèm theo gồm VAT − lợi ích trả chậm ((giá + chi phí) × chi phí vốn năm × số ngày / 365) + quy đổi bảo hành thiếu ((giá + chi phí) × % mỗi tháng × số tháng thiếu; không ghi số tháng coi là 0). Bảng so sánh và biên bản luôn hiện các thành phần và giá đánh giá; chỉ dùng để xếp hạng khi RFQ chọn.
- **Giới hạn:** điều khoản thanh toán / bảo hành dạng chữ cũ vẫn giữ để hiển thị nhưng không được tính; chia trúng theo dòng vẫn so theo đơn giá chào.

## 75. Kiểm tra giá trên bảng so sánh báo giá

- Mỗi dòng hiện **giá mua gần nhất** (quy về đơn vị của dòng, chỉ người xem được đơn hàng thấy).
- Đơn giá đánh dấu **▼ thấp bất thường** khi thấp hơn trung vị các báo giá hợp lệ khác hoặc lần mua gần nhất quá ngưỡng (mặc định 30%), **▲ cao bất thường** khi cao hơn trung vị quá ngưỡng (30%) hoặc cao hơn lần mua gần nhất quá ngưỡng cảnh báo giá (10%). Báo giá có **tổng thấp bất thường** được nêu tên trên đầu bảng.
- Chọn báo giá có tổng thấp bất thường phải **trình Giám đốc duyệt kết quả** (tắt được). Ngưỡng ở **Thiết lập → Kiểm tra trước khi mua → Chào giá**.

## 76. Hiệu lực báo giá

- NCC ghi **ngày báo giá có hiệu lực đến**. RFQ có ô **hiệu lực tối thiểu (ngày sau hạn nộp)**: khi đặt, cổng NCC bắt buộc ghi ngày và từ chối hiệu lực ngắn hơn; người mua nhập hộ cũng bị kiểm như vậy. Ngày hiệu lực không được trước hạn nộp.
- Bảng so sánh hiện hiệu lực từng báo giá (đỏ: đã hết; vàng: sắp hết). Báo giá **đã hết hiệu lực không đề xuất trúng / chia trúng / Giám đốc duyệt được**; người mua đề nghị NCC gia hạn rồi **Gia hạn** (ngày mới + căn cứ, ghi nhật ký RFQ).
- Cảnh báo **Báo giá sắp hết hiệu lực** (Thiết lập → Cảnh báo, mặc định 3 ngày trước hạn) nhắc người mua với RFQ đã mở chưa có kết quả.
- **Giới hạn:** báo giá không ghi hiệu lực thì không bị chặn; gia hạn do người mua ghi nhận (NCC chưa tự gia hạn trên cổng).

## 77. Chào giá cuối (thương thảo giá sau mở báo giá)

- Ở **bảng so sánh** (RFQ đã mở, đã đánh giá kỹ thuật, chưa có kết quả): **Mời chào giá cuối** – chọn NCC có báo giá hợp lệ (mặc định tất cả), hạn nộp (tối đa 30 ngày), nội dung gửi NCC. Mỗi RFQ một vòng. NCC được mời nhận email; giá lần đầu được giữ lại để so.
- NCC gửi giá chào cuối trên **cổng** (từng dòng, không cao hơn giá đã chào, không thêm dòng mới; gửi lại thay bản trước). Bản chào **niêm phong** đến khi mở, có mã biên nhận như báo giá.
- Trong lúc chờ không đề xuất / chia kết quả được. Hết hạn (hoặc mọi NCC được mời đã gửi) → **Mở giá chào cuối**: giá mới thay vào báo giá, bảng so sánh hiện giá lần đầu gạch ngang và dòng "Giá lần đầu"; xếp hạng lại theo giá mới. Giá tốt nhất giảm thì tự thêm một khoản vào **Theo dõi tiết kiệm** (loại Đàm phán, cơ sở = giá lần đầu thấp nhất gồm VAT).
- NCC gửi giá chào cuối qua email / văn bản: sau khi mở, người mua **Ghi nhận giá chào cuối** cho NCC đó (cùng quy tắc không cao hơn, bắt buộc ghi căn cứ). NCC không chào lại giữ giá lần đầu.
- **Giới hạn:** một vòng; giá theo bậc số lượng (nếu có) giữ nguyên.

## 78. Rủi ro và xếp loại NCC khi chọn kết quả

- Bảng so sánh hiện cho từng NCC: **mức rủi ro** (lần tính gần nhất ở Rủi ro nhà cung cấp), **xếp loại** và **tỷ lệ giao đúng hạn** 12 tháng (như báo cáo Xếp loại nhà cung cấp).
- NCC có rủi ro từ mức ngưỡng trở lên (mặc định **Cao**) hoặc xếp loại thuộc nhóm cần lưu ý (mặc định **D**) được đánh dấu **Cần lưu ý**; chọn NCC đó (đề xuất trúng hoặc chia trúng) phải **trình Giám đốc duyệt kết quả** kèm lý do. Đổi ở **Thiết lập → Kiểm tra trước khi mua → Rủi ro và xếp loại NCC**.
- **Giới hạn:** NCC chưa được tính rủi ro hiện "chưa tính" và không bị đánh dấu.

## 79. NCC gia hạn hiệu lực báo giá trên cổng

- Ở bảng so sánh, với báo giá có ngày hiệu lực: **Đề nghị NCC gia hạn** (ngày đề nghị phải sau hôm nay và sau hiệu lực hiện tại) → NCC nhận email.
- Trên cổng, NCC **Đồng ý gia hạn** (chọn ngày mới) hoặc **Không gia hạn**; nhật ký RFQ ghi lại và người mua nhận thông báo. Người mua vẫn có thể tự ghi nhận gia hạn khi NCC gửi văn bản (mục 76).

## 80. Phân công và tải việc của người mua

- Đề nghị khi được duyệt xong tự ghi **thời điểm duyệt** và tự giao cho **người mua phụ trách nhóm hàng** của dòng có dự toán lớn nhất (nhóm con chưa khai báo thì theo nhóm cha); người được giao nhận thông báo. Đề nghị đặt theo hợp đồng khung không tự giao.
- **Hợp đồng & thanh toán → Phân công & tải việc mua hàng** (mua hàng, Giám đốc):
  - **Tải việc** từng người mua: số đề nghị phụ trách và giá trị dự toán, RFQ đang mở, đơn hàng đang mở và giá trị, số việc quá hạn (đề nghị quá ngày cần hàng, RFQ quá hạn nộp chưa mở, đơn đã gửi NCC mà quá ngày giao).
  - **Đề nghị đã duyệt chưa có người phụ trách**: giao từng đề nghị, hoặc **Tự phân công theo nhóm hàng**.
  - **Người mua phụ trách theo nhóm hàng**: khai báo cho từng nhóm.
  - **Chuyển việc** (nghỉ phép, điều chuyển): chuyển đề nghị đang phụ trách, tùy chọn chuyển cả RFQ và đơn hàng đang mở; ghi nhật ký từng chứng từ.
- Trang đề nghị hiện **Người mua phụ trách** và cho đổi; danh sách đề nghị có thẻ **Tôi phụ trách**.
- Lập RFQ / đơn hàng từ đề nghị chưa có người phụ trách thì **người lập nhận phụ trách** đề nghị đó. Đổi người phụ trách một đề nghị thì **RFQ và đơn hàng đang mở** lập từ đề nghị đó (do người cũ phụ trách) chuyển theo, có ghi nhật ký.

## 81. Báo cáo thời gian chu kỳ mua sắm

- **Báo cáo → Thời gian chu kỳ mua sắm** (theo ngày đặt PO; lọc nhóm hàng, NCC): thời gian từng khâu – **duyệt đề nghị** (gửi duyệt → duyệt xong), **chờ mua** (duyệt xong → phát hành RFQ, hoặc lập PO khi không chào giá), **chào giá** (phát hành RFQ → lập PO), **duyệt & gửi PO**, **giao hàng** (gửi NCC → nhận đủ) – với trung bình, trung vị, P90.
- Tỷ lệ **kịp ngày cần hàng** của đề nghị và **NCC giao đúng hẹn**; bảng theo nhóm hàng, người mua, hình thức; NCC giao trễ; 30 đơn có chu kỳ dài nhất.
- Đơn thuộc gói gom nhiều đề nghị: khâu duyệt và tỷ lệ kịp ngày cần hàng tính **cho từng đề nghị**; khâu chờ mua tính từ đề nghị **duyệt sau cùng**; tổng tính từ đề nghị gửi sớm nhất. Có khâu riêng **NCC xác nhận** (gửi NCC → NCC xác nhận trên cổng) và **giao lần đầu**.
- Đề nghị duyệt trước khi hệ thống ghi mốc duyệt được điền gần đúng từ bước duyệt cuối trong nhật ký và **đánh dấu là ước tính**; báo cáo nêu số đơn dùng số liệu ước tính.

## 82. Thời gian giao thực tế của NCC và cảnh báo ngày cần hàng

- Bảng so sánh báo giá hiện cho từng NCC **thời gian giao thực tế trung bình**, tỷ lệ trễ và số đơn (24 tháng, đơn đã nhận đủ). NCC cam kết giao nhanh hơn hẳn thực tế trước đây (ít hơn trung bình quá 3 ngày và quá 30%) được đánh dấu "Cam kết … ngày, trước đây trung bình … ngày".
- Form và trang đề nghị cảnh báo khi **ngày cần hàng** còn ít ngày hơn thời gian điển hình của nhóm hàng (trung vị từ đề nghị đến nhận hàng, cần tối thiểu 3 đơn trong 24 tháng).
- Tỷ lệ trễ tính cả đơn **đã quá ngày giao hẹn mà chưa nhận đủ**; có thêm thời gian **giao lần đầu**. Thời gian giao trung bình tính trên đơn đã nhận đủ.
- Số liệu thời gian mua theo nhóm hàng được lưu tạm và **tự làm mới khi có phiếu nhận hoặc đơn hàng mới**.

## 83. Tiêu chí mẫu theo lĩnh vực của gói (kỹ thuật, năng lực, tài chính)

- **Bộ tiêu chí đánh giá** có thêm **Lĩnh vực áp dụng** (danh mục "Lĩnh vực mua sắm": Hàng hóa, Xây lắp, Dịch vụ tư vấn, Dịch vụ phi tư vấn, Hỗn hợp); để trống = bộ chung. Danh sách bộ tiêu chí lọc được theo lĩnh vực, mỗi bộ hiện nhãn lĩnh vực.
- Loại mới **Đánh giá HSDT – tài chính**; gói thầu có ô **Tiêu chuẩn đánh giá về tài chính** (sửa lỗi, hiệu chỉnh sai lệch, giảm giá, chi phí quy đổi, ưu đãi, xếp hạng), hiện trong trang gói thầu, thông báo mời thầu, cổng NCC và file xuất thông báo.
- **Lập gói thầu từ gói mua sắm**: ba ô tiêu chí kỹ thuật / năng lực / tài chính được **nạp sẵn** từ bộ **đúng lĩnh vực** của gói (lĩnh vực chính và lĩnh vực bổ sung), mỗi loại lấy bộ đang dùng đầu tiên theo tên. Không có bộ đúng lĩnh vực thì không nạp (không lấy bộ chung). Form báo đã nạp bộ nào để người lập rà soát.
- Nút **Chèn từ bộ tiêu chí** trên form gói thầu xếp bộ đúng lĩnh vực lên đầu (đánh dấu ★), rồi bộ chung, cuối cùng bộ của lĩnh vực khác (ghi tên lĩnh vực).
- Lần khởi động đầu sau khi nâng cấp, hệ thống thêm một lần các **bộ mẫu theo lĩnh vực**: kỹ thuật – xây lắp / hàng hóa / tư vấn / phi tư vấn, năng lực – xây lắp / tư vấn, tài chính – giá đánh giá thấp nhất / kết hợp kỹ thuật và giá; bộ mẫu năng lực hàng hóa cũ được gắn lĩnh vực Hàng hóa. Xóa hoặc sửa bộ mẫu thì không bị nạp lại. Nội dung là **mẫu tham khảo** – rà soát theo quy định hiện hành và tính chất gói.

## 84. Tiến độ từng bước của gói thầu và chào giá cạnh tranh

- **Thiết lập → Các bước quy trình** (Quản trị), hai thẻ:
  - **Gói thầu** – 10 bước hệ thống: lập kế hoạch & HSMT → phê duyệt & phát hành → chuẩn bị HSDT – đóng thầu → mở thầu → đánh giá HSDT → thương thảo → thẩm định → phê duyệt kết quả → công khai kết quả – hết hạn kiến nghị → ký hợp đồng.
  - **Chào giá cạnh tranh** – 7 bước: lập & phát hành hồ sơ → nhận báo giá – hết hạn nộp → mở báo giá → chào giá cuối → đánh giá, đề xuất kết quả → phê duyệt kết quả → đặt hàng.
  - Đặt **số ngày** cho từng bước; tắt được các bước tùy chọn (thương thảo, thẩm định, kiến nghị, chào giá cuối); thêm **bước bổ sung** (ví dụ xin ý kiến pháp chế, họp hội đồng) đứng sau một bước hệ thống.
- **Hạn** mỗi bước = ngày bước trước hoàn thành (chưa xong thì hạn của bước trước; đang trễ thì tính từ hôm nay) + số ngày. Bước đóng thầu theo **thời điểm đóng thầu**, bước nhận báo giá theo **hạn nộp báo giá**, bước kiến nghị theo **hạn kiến nghị**.
- **Mốc hoàn thành** lấy từ dữ liệu sẵn có, nên chứng từ cũ cũng có tiến độ ngay:
  - Gói thầu: ngày trình KH & HSMT, ngày phát hành, đóng thầu, mở thầu, lần đàm phán đầu, ngày trình kết quả, báo cáo thẩm định, ngày phê duyệt kết quả, hết hạn kiến nghị (không còn kiến nghị chờ xử lý), ngày ký hợp đồng.
  - Chào giá: ngày phát hành RFQ, hạn nộp, ngày mở báo giá, ngày mở giá chào cuối, ngày đề xuất kết quả, ngày duyệt kết quả, ngày lập đơn hàng đầu tiên.
  - Kết quả bị trả lại / kiến nghị được chấp nhận thì bước đó coi như chưa xong. Không giao thẩm định / không mời chào giá cuối thì bước đó "Không áp dụng".
- Trang gói thầu và trang hồ sơ chào giá có thẻ **Tiến độ từng bước** (hạn, ngày hoàn thành, đúng hạn / trễ bao nhiêu ngày). Mua hàng bấm **Cập nhật** để đặt **hạn riêng** cho chứng từ này (trừ bước có hạn theo dữ liệu), ghi chú, và đánh dấu hoàn thành **bước bổ sung**; mỗi lần cập nhật ghi lịch sử chứng từ.
- **Đấu thầu → Tiến độ từng bước** và **Chào giá cạnh tranh → Tiến độ từng bước**: mọi chứng từ với bước hiện tại, hạn, quá hạn, chuỗi chấm tiến độ và ngày dự kiến hoàn tất; lọc đang thực hiện / quá hạn / hoàn tất / đã hủy, theo bước hiện tại.
- Bước hiện tại là bước chưa xong đầu tiên **sau bước hệ thống cuối cùng đã xong**; bước bổ sung chưa đánh dấu mà các bước sau đã xong hiện "Chưa đánh dấu".
- Cảnh báo **Quá hạn bước (gói thầu, chào giá)** (Thiết lập → Cảnh báo): báo người phụ trách và Giám đốc khi bước hiện tại quá hạn hơn số ngày ân hạn, nhắc lại mỗi tuần.

## 85. Trường tùy biến (thêm thông tin vào form không cần sửa mã)

- **Thiết lập → Trường tùy biến** (Quản trị): thêm trường cho **gói mua sắm, đề nghị mua hàng, gói thầu, hợp đồng, nhà cung cấp**. Kiểu dữ liệu: văn bản ngắn, văn bản dài, số, ngày, chọn một trong danh sách, có / không; tùy chọn bắt buộc, hướng dẫn nhập, **hiện trong danh sách**, **độ rộng** và **nhóm** trên form.
- **Thiết kế form (kéo thả)**: kéo các trường để đổi thứ tự (hoặc nút ↑ ↓), chọn độ rộng 1/4, 1/3, 1/2, cả dòng, đặt nhóm (mỗi nhóm là một thẻ trên form), bật hiện trong danh sách; khung bên phải xem trước bố cục; bấm **Lưu bố cục**.
- Trường hiện trong form nhập (gói, đề nghị, gói thầu, nhà cung cấp; hợp đồng: form ký hợp đồng và **Sửa thông tin bổ sung** trên trang hợp đồng) và trên trang chi tiết (chỉ trường đã có giá trị). Giá trị được kiểm tra theo kiểu; form báo lỗi thì giữ giá trị vừa nhập.
- **Danh sách** gói mua sắm, đề nghị, gói thầu, hợp đồng, nhà cung cấp:
  - Bộ lọc **Trường tùy biến**: văn bản – có chứa; lựa chọn – bằng; số / ngày – khoảng từ … đến; có / không – "Không" gồm cả chứng từ chưa nhập.
  - Trường bật "Hiện trong danh sách" thành **cột** (ẩn / hiện bằng nút Cột như các cột khác). **Xuất Excel** của bảng và nút xuất toàn bộ đề nghị đều có các cột này.
- **Báo cáo động**: mỗi trường là một cột / điều kiện lọc trong các nguồn liên quan (đề nghị, dòng đơn hàng, đơn hàng, báo giá, hồ sơ dự thầu, tờ trình chỉ định, hợp đồng, nhà cung cấp) – nguồn có nhiều loại chứng từ ghi rõ "(gói)", "(đề nghị)", "(NCC)"…; trường đã ngừng dùng vẫn chạy được trong báo cáo cũ.
- **Ứng dụng điện thoại**: form lập / sửa đề nghị có các trường tùy biến của đề nghị (kiểm tra bắt buộc như web); trang chi tiết đề nghị (cả khi duyệt) hiện các giá trị đã nhập. Bản ứng dụng cũ không gửi trường tùy biến thì giá trị trên máy chủ giữ nguyên.
- Trường đã có dữ liệu: không đổi được kiểu dữ liệu / loại chứng từ, không bỏ được lựa chọn đang dùng; **xóa** thì chỉ **ngừng dùng** (giá trị cũ vẫn xem được trên trang chi tiết). Gỡ dữ liệu mẫu xóa cả giá trị trường tùy biến của chứng từ mẫu.
- Giới hạn: trên điện thoại mới có trường tùy biến của **đề nghị mua hàng**; form kéo thả sắp xếp **các trường tùy biến**, không đổi bố cục các ô có sẵn của form.

## 86. Luồng duyệt cho đề nghị thanh toán

- **Thiết lập → Luồng duyệt**: loại chứng từ có thêm **Đề nghị thanh toán**. Luồng khớp theo pháp nhân, phòng ban người lập, nhóm hàng của đơn / hợp đồng và **số thực chi**; các bước như luồng đề nghị / đơn hàng (nhiều cấp, song song, vai trò hoặc đích danh, trưởng đơn vị, hạn SLA, chuyển cấp). Công cụ **thử luồng** chọn được loại này.
- Đề nghị thanh toán lập từ hóa đơn, hợp đồng (đợt, tạm ứng), nghiệm thu, quyết toán, hoàn trả tiền giữ lại đều tự đi theo luồng khớp; bỏ chiết khấu thanh toán sớm sau khi đã duyệt thì trình lại từ đầu.
- Người duyệt bước hiện tại nhận thông báo, thấy đề nghị trong **Chờ tôi duyệt → Đề nghị thanh toán** và trên trang đề nghị (có tiến trình các bước). Người duyệt ngoài bộ phận mua hàng / kế toán (ví dụ trưởng phòng) mở được đề nghị mình duyệt. Duyệt bước cuối mới chuyển sang "Đã duyệt – chờ chi" (áp khấu trừ thuế như cũ); từ chối ở bất kỳ bước nào là từ chối đề nghị.
- Không có luồng khớp: giữ quy tắc cũ – Giám đốc duyệt. Quy tắc phân tách nhiệm vụ (không tự đề nghị – tự duyệt, người nhận hàng không duyệt thanh toán) áp dụng ở mọi bước.
- Ứng dụng điện thoại: mục chờ duyệt chỉ hiện đề nghị đang tới bước của người dùng (Giám đốc thấy thêm đề nghị không đi theo luồng); duyệt / từ chối trên điện thoại đi đúng luồng như web.
- Giới hạn: xem mục 87 cho tờ trình chỉ định thầu, kế hoạch mua sắm và KHLCNT; các chứng từ còn lại vẫn theo quy trình phê duyệt sẵn có.

## 87. Luồng duyệt cho tờ trình chỉ định thầu, kế hoạch mua sắm, KHLCNT

- **Thiết lập → Luồng duyệt → + Luồng chứng từ khác**: thêm luồng cho **Tờ trình chỉ định thầu**, **Kế hoạch mua sắm** hoặc **Kế hoạch lựa chọn NCC** (cũng chọn được trong công cụ thử luồng). Các bước như luồng đề nghị / đơn hàng.
- Khớp luồng theo:

  | Chứng từ | Phòng ban | Nhóm hàng | Giá trị |
  |---|---|---|---|
  | Tờ trình chỉ định thầu | của đề nghị gốc | các dòng tờ trình | sau thương thảo, gồm VAT |
  | Kế hoạch mua sắm | của kế hoạch | các dòng kế hoạch | tổng kế hoạch |
  | KHLCNT | của các đề nghị trong gói (nếu chung một phòng ban), nếu không thì của người trình | hàng trong các đề nghị | tổng giá gói |

- Khi trình, chứng từ tự đi theo luồng khớp. Người duyệt bước hiện tại sẽ:
  - nhận thông báo;
  - thấy chứng từ ở **Chờ tôi duyệt**, có ghi bước đang chờ (hộp thư có thêm mục **Kế hoạch mua sắm chờ duyệt**);
  - mở được chứng từ và tệp đính kèm dù không thuộc mua hàng hay Ban giám đốc (ví dụ kế toán trưởng).
- **Kết quả duyệt:**
  - Duyệt bước cuối có tác dụng như Giám đốc duyệt trước đây: tờ trình sinh PO nháp, các gói trong KHLCNT chuyển "Đã duyệt", kế hoạch dùng được để gom nhu cầu.
  - Từ chối ở bất kỳ bước nào là trả lại chứng từ. Trình lại thì bắt đầu một vòng duyệt mới.
- **Bỏ qua bước:** nếu chỉ chính người trình giữ cấp duyệt của một bước và bước đó không có nơi chuyển cấp, bước được tự bỏ qua và ghi nhật ký. Ví dụ: trưởng bộ phận trình kế hoạch thì bỏ qua bước "Trưởng bộ phận".
- **Không tự duyệt:** người lập tờ trình hoặc KHLCNT không duyệt chính chứng từ đó.
- Không có luồng khớp, hoặc luồng không có bước nào áp dụng với giá trị này: Giám đốc duyệt như trước.
- Hủy tờ trình đang chờ duyệt thì dừng các bước còn lại.
- **Ứng dụng điện thoại:** mục chờ duyệt và quyết định của ba loại chứng từ này đi đúng luồng như web.
- **Giới hạn:** HSMT, kết quả lựa chọn nhà thầu, kết quả chào hàng, hợp đồng và phụ lục vẫn theo quy trình phê duyệt sẵn có.
