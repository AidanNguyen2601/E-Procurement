# Ứng dụng điện thoại E-Procurement (Flutter)

Dành cho việc hay làm khi không ngồi ở máy:

- Việc cần làm và số liệu chính.
- Duyệt / từ chối có ký mật khẩu: đề nghị, đơn hàng, kết quả chào hàng, chỉ định thầu, kế hoạch và kết quả đấu thầu, kế hoạch lựa chọn nhà thầu, danh sách ngắn, bảng giá tiêu chuẩn. Hồ sơ đấu thầu là bản tóm tắt; tệp đính kèm xem trên web.
- Lập và sửa đề nghị mua hàng, theo dõi đề nghị của mình.
- Thông báo trên máy, đổi mật khẩu, chọn pháp nhân.

Báo cáo thẩm định và giải quyết kiến nghị đấu thầu vẫn làm trên web.

## Chuẩn bị (một lần)

1. Cài Flutter SDK (bản đã dùng: 3.50, kênh stable) và thêm thư mục `flutter\bin` vào PATH.
2. Cài Android Studio: `winget install --id Google.AndroidStudio -e` (trình cài hỏi chấp nhận giấy phép Android SDK).
3. Mở Android Studio, làm theo trình thiết lập để tải Android SDK; vào **SDK Manager → SDK Tools** tick **Android SDK Command-line Tools**; vào **Device Manager** tạo một máy ảo.
4. `flutter doctor --android-licenses`, rồi `flutter doctor` (mục Android không còn dấu ✗).
5. `cd mobile` rồi `flutter pub get`.

Giao diện dùng gói `material_ui` (Flutter 3.50 tách Material khỏi SDK).

## Chạy trên giả lập

1. Chạy hệ thống web: `docker compose up -d --build` ở thư mục gốc (cổng 8110).
2. Mở máy ảo Android, rồi trong `mobile/`: `flutter run`.
3. Địa chỉ máy chủ mặc định `http://10.0.2.2:8110` (trong giả lập, `10.0.2.2` là máy tính của bạn).

Điện thoại thật cùng Wi-Fi: đổi địa chỉ ở màn hình đăng nhập thành `http://<IP máy tính>:8110`.

## Kiểm thử

```bash
flutter analyze
flutter test
# thêm bài đối chiếu dữ liệu với hệ thống đang chạy (chỉ đọc):
EPROC_URL=http://localhost:8110 flutter test
```

Kiểm thử API trên hệ thống thật: `tests/e2e/mobile-api.js` (chạy cùng `bash tests/e2e/run.sh`).

## Bảo mật

- Mã đăng nhập nằm trong kho bảo mật của máy; máy chủ chỉ lưu bản băm. Hết hạn sau 30 ngày, hoặc 7 ngày không dùng.
- Khóa tài khoản, đổi mật khẩu, bật 2FA làm phiên cũ mất hiệu lực ngay.
- Duyệt / từ chối vẫn ký bằng mật khẩu như trên web.
- Dùng thật phải chạy máy chủ qua **HTTPS**: qua `http://` mật khẩu đi không mã hóa. Ứng dụng không tự chặn `http://`, nên đây là việc phải làm ở máy chủ.
- Chưa hỗ trợ đăng nhập SSO và tải tệp lên từ điện thoại.
- Thông báo: ứng dụng tự hỏi máy chủ (mỗi phút khi mở, từ 15 phút khi đã đóng), không dùng dịch vụ đẩy; Android có thể hoãn để tiết kiệm pin.

## Bản phát hành (cửa hàng ứng dụng / phát nội bộ)

1. Tạo khóa ký **một lần** và cất ở nơi an toàn (mất khóa là không cập nhật được ứng dụng đã phát hành):
   ```bash
   keytool -genkey -v -keystore eproc-release.jks -keyalg RSA -keysize 2048 -validity 10000 -alias eproc
   ```
2. Tạo `mobile/android/key.properties` (đã được `.gitignore`, **không đưa vào git**):
   ```properties
   storeFile=C:/khoa/eproc-release.jks
   storePassword=...
   keyAlias=eproc
   keyPassword=...
   ```
3. Tăng `version:` trong `pubspec.yaml` (phần sau dấu `+` là số bản dựng, phải tăng mỗi lần phát hành), rồi build:
   ```bash
   flutter build appbundle --release   # gói .aab đưa lên Google Play
   flutter build apk --release         # tệp .apk cài trực tiếp / phát nội bộ
   ```
4. Ở máy build chính thức đặt `EPROC_REQUIRE_RELEASE_KEY=1`: thiếu `key.properties` thì build **dừng** thay vì âm thầm ký bằng khóa debug.

Không có `key.properties`, bản release vẫn build được nhưng ký bằng khóa debug – chỉ để chạy thử. CI của dự án đính kèm đúng loại APK này (xem tên tệp `eprocurement-apk-ky-bang-khoa-debug`), **không** đưa lên cửa hàng được.

Máy chủ phải dùng **HTTPS** khi phát hành; nhập địa chỉ máy chủ ở màn hình đăng nhập (Cài đặt máy chủ).

## Khi mất mạng, thiết bị, hai lớp

- **Ngoại tuyến:** ứng dụng giữ bản tải gần nhất của các màn hình đã xem (mã hóa trong kho bảo mật của máy, xóa khi đăng xuất) và hiện dải cam kèm giờ của dữ liệu. Chỉ **xem** được; duyệt, lập đề nghị và đổi mật khẩu luôn cần mạng.
- **Thiết bị đăng nhập:** menu tài khoản → *Thiết bị đăng nhập* để thu hồi máy cũ hoặc bị mất. Quản trị làm thay ở web: Thiết lập → Người dùng → sửa người dùng.
- **Xác thực hai lớp:** menu tài khoản → *Xác thực hai lớp* (nhập khóa vào ứng dụng xác thực rồi xác nhận mã 6 số; lưu mã khôi phục).
- **Tệp đính kèm:** xem và tải ở màn hình chi tiết hồ sơ, đúng quyền như web (Giám đốc, Mua hàng, Quản trị). Chưa tải tệp lên từ điện thoại vì web cũng chỉ cho đính kèm khi hồ sơ còn đang soạn.
- **Bấm thông báo:** mở thẳng hồ sơ liên quan.

## Tính năng bổ sung (phiên bản 0.2.0)

- Duyệt thêm: thanh toán, hóa đơn, đổi tài khoản NCC, kế hoạch năm, chuyển ngân sách, phụ lục / quyết toán / điều chỉnh giá hợp đồng; duyệt hàng loạt; tìm, lọc, sắp xếp, tải thêm.
- Bảo mật: ký bằng vân tay / khuôn mặt (khóa ký của thiết bị), khóa ứng dụng, chặn chụp màn hình (bản release).
- Cài đặt: ngôn ngữ Việt / Anh, giao diện sáng / tối, thông báo (loại, giờ im lặng), ủy quyền duyệt, chia sẻ hồ sơ (văn bản + liên kết web).
- Máy tính bảng / ngang: thanh điều hướng bên trái khi rộng từ 600dp.
- Nhận hàng bằng quét mã: Trang chủ → **Nhận hàng**; quét QR trên bản in PO (`EPROC:PO:<Số PO>`) hoặc mã vạch mặt hàng (`Item.Barcode`) để cộng 1 vào dòng tương ứng, rồi xác nhận tạo phiếu nhập kho. Cần quyền **Camera** (`mobile_scanner`, ML Kit); từ chối quyền vẫn nhập mã tay được. Trên emulator camera ảo chỉ mở được cảnh giả, muốn thử giải mã thật phải dùng điện thoại thật hoặc đưa ảnh mã vào cảnh của emulator. Test: `test/receiving_test.dart` (camera giả qua `CameraBuilder`).
- Ảnh hàng nhận: màn **Nhận hàng** có phần chụp / chọn tối đa 6 ảnh (`image_picker`, tự thu nhỏ 1600 px), gửi lên `POST receiving/receipts/{số phiếu}/photos` sau khi lập phiếu; công ty có nhiều kho thì chọn **Kho nhập** (`warehouseId`). Camera thật chưa thử trên điện thoại; kiểm thử bằng giả lập (`test/receiving_test.dart`).
- Kiểm kê: menu tài khoản → **Kiểm kê kho** (`GET/POST stocktakes`, `POST stocktakes/{id}/count`, `POST stocktakes/{id}/lines`), đếm mù, quét mã. Số đang gõ lưu nháp trên máy (`stocktakeDraft:<id>`).
- Chuyển kho: nút **Chuyển kho** trong màn Kiểm kê (`GET stock/item`, `POST transfers`).
- Yêu cầu cấp phát: menu tài khoản → **Yêu cầu cấp phát** (`GET/POST stock-requests`, `GET stock-requests/items`, `POST stock-requests/{id}/cancel`); duyệt qua `documents/stock-request/{id}`.
- Xuất kho theo phiếu: menu tài khoản → **Xuất kho theo phiếu** (`GET stock-requests/to-issue`, `GET/POST stock-requests/{id}/issue`), chọn lô từng dòng.
- Mã GS1: `lib/gs1.dart` (GTIN, lô, hạn dùng), dùng khi nhận hàng và kiểm kê.
- Mất mạng: `Api.submit` giữ thao tác ghi vào hàng chờ (`outbox`) kèm header `Idempotency-Key`; `flushOutbox` gửi lại; màn **Chờ gửi** (`screens/outbox.dart`).
- Thông báo đẩy: `lib/push.dart` lấy thông số Firebase từ `GET push/config` (không cần `google-services.json`) và gửi mã thiết bị lên `POST push/token`; tin đẩy chỉ chứa mã thông báo và đánh thức `NotificationPoller` (cả khi ứng dụng đóng) nên bấm vào mở đúng hồ sơ; máy chủ chưa cấu hình thì không làm gì (xem docs/VAN-HANH.md mục 44).
- Vận hành: kiểm tra phiên bản bắt buộc / khuyến nghị (`Mobile:MinVersion`, `LatestVersion`, `UpdateUrl` ở máy chủ), tự gửi báo lỗi về máy chủ. Khi phát hành nhớ tăng `version` trong `pubspec.yaml` và `appVersion` trong `lib/version.dart`.
