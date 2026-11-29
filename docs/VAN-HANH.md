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
