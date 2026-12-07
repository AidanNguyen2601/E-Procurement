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
- Chưa hỗ trợ đăng nhập SSO, bật 2FA, đính kèm tệp trong ứng dụng.
- Thông báo: ứng dụng tự hỏi máy chủ (mỗi phút khi mở, từ 15 phút khi đã đóng), không dùng dịch vụ đẩy; Android có thể hoãn để tiết kiệm pin.
