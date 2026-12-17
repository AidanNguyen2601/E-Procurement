import 'package:flutter/foundation.dart' show ValueNotifier;

/// Ngôn ngữ giao diện: tiếng Việt là bản gốc, tiếng Anh dịch theo từ điển bên dưới.
/// Chỉ dịch chữ của ứng dụng; tên, số chứng từ và nội dung người dùng nhập giữ nguyên.
abstract final class Lang {
  static bool _en = false;
  static bool get en => _en;
  /// Đổi ngôn ngữ thì báo cho mọi `Text` dựng lại (kể cả widget `const` không tự dựng lại).
  static set en(bool value) {
    if (_en == value) return;
    _en = value;
    changes.value = value;
  }
  static final ValueNotifier<bool> changes = ValueNotifier<bool>(false);
}

/// Dịch [vi] sang ngôn ngữ đang chọn; không có bản dịch thì giữ nguyên.
String tr(String vi) {
  if (!Lang.en || vi.isEmpty) return vi;
  final exact = _en[vi];
  if (exact != null) return exact;
  for (final p in _patterns) {
    final match = p.$1.firstMatch(vi);
    if (match != null) return p.$2(match);
  }
  return vi;
}

String _g(RegExpMatch m, int i) => tr(m.group(i) ?? '');

final _patterns = <(RegExp, String Function(RegExpMatch))>[
  (RegExp(r'^Duyệt (\d+) hồ sơ · (.+)$'), (m) => 'Approve ${m[1]} documents · ${m[2]}'),
  (RegExp(r'^Duyệt (\d+) hồ sơ$'), (m) => 'Approve ${m[1]} documents'),
  (RegExp(r'^Đã duyệt (\d+)/(\d+) hồ sơ\.(?: Chưa duyệt được: (.*))?$'),
      (m) => 'Approved ${m[1]}/${m[2]} documents.${m[3] == null ? '' : ' Could not approve: ${m[3]}'}'),
  (RegExp(r'^Bạn → (.+)$'), (m) => 'You → ${m[1]}'),
  (RegExp(r'^(.+) → bạn$'), (m) => '${m[1]} → you'),
  (RegExp(r'^Từ (.+)$'), (m) => 'From ${m[1]}'),
  (RegExp(r'^Đến (.+)$'), (m) => 'To ${m[1]}'),
  (RegExp(r'^Không báo từ (.+) đến (.+)$'), (m) => 'Quiet from ${m[1]} to ${m[2]}'),
  (RegExp(r'^Tổng dự toán: (.+)$'), (m) => 'Estimated total: ${m[1]}'),
  (RegExp(r'^Dùng lần cuối (.+)$'), (m) => 'Last used ${m[1]}'),
  (RegExp(r'^Đăng nhập (\d.+)$'), (m) => 'Signed in ${m[1]}'),
  (RegExp(r'^Đang ngoại tuyến – dữ liệu lúc (.+)$'), (m) => 'Offline – data from ${m[1]}'),
  (RegExp(r'^Tệp đính kèm \((\d+)\)$'), (m) => 'Attachments (${m[1]})'),
  (RegExp(r'^Có bản (.+) mới hơn \(bạn đang dùng (.+?)\)\.(.*)$'), (m) => 'Version ${m[1]} is available (you have ${m[2]}).${m[3]}'),
  (RegExp(r'^Bạn đang dùng phiên bản (.+?); hệ thống yêu cầu từ (.+?) trở lên\.(?:\nTải bản mới tại: (.*))?$'),
      (m) => 'You are using version ${m[1]}; the system requires ${m[2]} or later.${m[3] == null ? '' : '\nGet the new version at: ${m[3]}'}'),
  (RegExp(r'^Đã sao chép (.+)\.$'), (m) => 'Copied ${_g(m, 1)}.'),
  (RegExp(r'^Còn (\d+) mã khôi phục\.$'), (m) => '${m[1]} recovery codes left.'),
  (RegExp(r'^Tài khoản: (.+) · Loại: theo thời gian$'), (m) => 'Account: ${m[1]} · Type: time-based'),
  (RegExp(r'^“(.+)” sẽ bị đăng xuất ngay và phải đăng nhập lại\.$'), (m) => '“${m[1]}” will be signed out immediately and must sign in again.'),
  (RegExp(r'^Máy chưa có ứng dụng mở được tệp này \((.+)\)\.$'), (m) => 'No app on this device can open this file (${m[1]}).'),
  (RegExp(r'^Không tải được tệp \((\d+)\)\.$'), (m) => 'Could not download the file (${m[1]}).'),
  (RegExp(r'^Lỗi máy chủ \((\d+)\)\.$'), (m) => 'Server error (${m[1]}).'),
  (RegExp(r'^Không kết nối được máy chủ (.+)\.$'), (m) => 'Cannot reach the server ${m[1]}.'),
  (RegExp(r'^Bạn có (\d+) thông báo mới\.$'), (m) => 'You have ${m[1]} new notifications.'),
  (RegExp(r'^Số tiền: (.+)$'), (m) => 'Amount: ${m[1]}'),
  (RegExp(r'^Trạng thái: (.+)$'), (m) => 'Status: ${m[1]}'),
];

const _en = <String, String>{
  // chung
  'Đăng xuất': 'Sign out', 'Hủy': 'Cancel', 'Huỷ': 'Cancel', 'Xác nhận': 'Confirm', 'Đồng ý': 'OK', 'Thử lại': 'Retry',
  'Đang gửi…': 'Sending…', 'Tất cả': 'All', 'Khác': 'Other', 'Tắt': 'Off', 'Sáng': 'Light', 'Tối': 'Dark',
  // đăng nhập
  'Đã đổi mật khẩu – đăng nhập bằng mật khẩu mới.': 'Password changed – sign in with the new password.',
  'Mua sắm và phê duyệt mọi lúc': 'Procure and approve anywhere',
  'Tên đăng nhập': 'Username', 'Mật khẩu': 'Password', 'Ẩn mật khẩu': 'Hide password', 'Hiện mật khẩu': 'Show password',
  'Mã xác thực hai lớp': 'Two-factor code', 'Đang đăng nhập…': 'Signing in…', 'Đăng nhập': 'Sign in',
  'Địa chỉ máy chủ': 'Server address', 'Ẩn cài đặt máy chủ': 'Hide server settings', 'Cài đặt máy chủ': 'Server settings',
  // mật khẩu
  'Hai lần nhập mật khẩu mới chưa khớp.': 'The two new passwords do not match.', 'Đổi mật khẩu': 'Change password',
  'Mật khẩu hiện tại': 'Current password', 'Mật khẩu mới': 'New password', 'Nhập lại mật khẩu mới': 'Repeat new password',
  // khung chính
  'Trang chủ': 'Home', 'Chờ duyệt': 'Pending', 'Đề nghị': 'Requests', 'Thông báo': 'Notifications',
  'Chọn pháp nhân': 'Choose legal entity', 'Toàn tập đoàn': 'Whole group', 'Tài khoản': 'Account',
  'Xác thực hai lớp': 'Two-factor authentication', 'Ủy quyền duyệt': 'Approval delegation', 'Cài đặt': 'Settings',
  'Thiết bị đăng nhập': 'Signed-in devices', 'Tài khoản chưa được gán pháp nhân.': 'This account is not assigned to a legal entity.',
  // trang chủ & danh sách
  'Việc cần làm': 'To do', 'Không có việc đang chờ.': 'Nothing waiting.', 'Số liệu': 'Figures',
  'Không có hồ sơ nào chờ bạn duyệt.': 'No documents are waiting for your approval.',
  'Mặc định': 'Default', 'Mới nhất trước': 'Newest first', 'Cũ nhất trước': 'Oldest first', 'Số tiền lớn trước': 'Largest amount first',
  'Làm trên web': 'Do on the web', 'Khẩn': 'Urgent', 'Bạn chưa có đề nghị mua hàng.': 'You have no purchase requests.',
  'Nháp': 'Draft', 'Đã duyệt': 'Approved', 'Từ chối': 'Rejected', 'Tạo đề nghị': 'New request', 'Chưa có thông báo.': 'No notifications.',
  'Chưa đọc': 'Unread', 'Liên quan hồ sơ': 'Linked to a document', 'Đánh dấu đã đọc tất cả': 'Mark all as read',
  'Tìm theo số, tên, người lập…': 'Search by number, name, author…', 'Sắp xếp': 'Sort', 'Không có kết quả khớp.': 'No matching results.',
  'Tải thêm': 'Load more', 'Bỏ chọn': 'Clear selection',
  // loại hồ sơ
  'Đề nghị mua': 'Purchase request', 'Đơn hàng': 'Purchase order', 'Chào giá': 'RFQ', 'Chỉ định thầu': 'Direct award',
  'Kế hoạch thầu': 'Tender plan', 'Kết quả thầu': 'Tender result', 'KHLCNT': 'Selection plan', 'Sơ tuyển': 'Prequalification',
  'Bảng giá': 'Price list', 'Thanh toán': 'Payment', 'Hóa đơn lệch': 'Invoice mismatch', 'Đổi tài khoản NCC': 'Vendor bank change',
  'Điều chỉnh đơn': 'Order amendment', 'Kế hoạch năm': 'Annual plan', 'Chuyển ngân sách': 'Budget transfer', 'Phụ lục HĐ': 'Contract amendment',
  'Quyết toán HĐ': 'Contract settlement', 'Điều chỉnh giá': 'Price adjustment', 'Hồ sơ': 'Document',
  'Tài chính': 'Finance', 'Hợp đồng': 'Contracts', 'Lựa chọn NCC': 'Vendor selection', 'Kế hoạch': 'Plans',
  // chứng từ
  'Chứng từ': 'Document', 'Chia sẻ': 'Share', 'Sửa': 'Edit', 'Trả lại': 'Return', 'Duyệt': 'Approve',
  'Hàng hóa / dịch vụ': 'Goods / services', 'Nội dung': 'Content', 'Lịch sử xử lý': 'History',
  'Nhập lý do.': 'Enter a reason.', 'Nhập mật khẩu để ký xác nhận.': 'Enter your password to sign.',
  'Xác nhận ký duyệt': 'Confirm approval signature', 'Xác nhận ký quyết định': 'Confirm decision signature',
  'Chưa xác nhận được vân tay / khuôn mặt.': 'Fingerprint / face not confirmed.', 'Duyệt chứng từ': 'Approve document',
  'Không duyệt': 'Do not approve', 'Lý do': 'Reason', 'Ý kiến (tùy chọn)': 'Comment (optional)', 'Mật khẩu để ký': 'Signing password',
  'Ký bằng vân tay / khuôn mặt': 'Sign with fingerprint / face', 'Dùng mật khẩu': 'Use password',
  // đề nghị mua
  'Bình thường': 'Normal', 'Rất khẩn': 'Very urgent', 'Đề nghị mua hàng mới': 'New purchase request', 'Sửa đề nghị': 'Edit request',
  'Nội dung đề nghị': 'Request title', 'Ngày cần hàng': 'Needed by', 'Mức độ': 'Priority', 'Mục đích sử dụng': 'Purpose',
  'Thêm từ danh mục': 'Add from catalog', 'Dòng tự nhập': 'Free-text line', 'Lưu nháp': 'Save draft', 'Gửi duyệt': 'Submit for approval',
  'Xóa dòng': 'Remove line', 'Số lượng': 'Quantity', 'Đơn giá dự kiến (đ)': 'Estimated unit price (VND)', 'Tìm theo mã hoặc tên': 'Search by code or name',
  // thiết bị đăng nhập
  'Đăng xuất thiết bị này?': 'Sign out this device?', 'Thu hồi thiết bị?': 'Revoke this device?',
  'Bạn sẽ phải đăng nhập lại trên thiết bị này.': 'You will have to sign in again on this device.',
  'Thiết bị mất hoặc không còn dùng nên được thu hồi ngay để không ai vào được tài khoản của bạn.':
      'Revoke lost or unused devices right away so nobody can get into your account.',
  'Thiết bị này': 'This device', 'Thu hồi': 'Revoke',
  // xác thực hai lớp
  'Đang bật': 'On', 'Chưa bật': 'Off', 'Vai trò của bạn bắt buộc bật xác thực hai lớp.': 'Your role requires two-factor authentication.',
  'Thêm một mã 6 số từ ứng dụng xác thực mỗi lần đăng nhập.': 'Adds a 6-digit code from an authenticator app at each sign-in.',
  'Bật xác thực hai lớp': 'Turn on two-factor authentication', 'Không thể tắt vì vai trò của bạn bắt buộc xác thực hai lớp.': 'It cannot be turned off because your role requires two-factor authentication.',
  'Tắt xác thực hai lớp': 'Turn off two-factor authentication', 'Mã 6 số hoặc mã khôi phục': '6-digit code or recovery code',
  '1. Mở ứng dụng xác thực (Google Authenticator, Microsoft Authenticator, Authy…) và thêm tài khoản bằng khóa này:':
      '1. Open an authenticator app (Google Authenticator, Microsoft Authenticator, Authy…) and add an account with this key:',
  'khóa': 'key', 'Sao chép khóa': 'Copy key', '2. Nhập mã 6 số đang hiển thị trong ứng dụng xác thực:': '2. Enter the 6-digit code shown in the authenticator app:',
  'Mã 6 số': '6-digit code', 'Xác nhận và bật': 'Confirm and turn on', 'Đã bật xác thực hai lớp': 'Two-factor authentication is on',
  'Lưu các mã khôi phục dưới đây ở nơi an toàn. Mỗi mã dùng được một lần khi mất điện thoại, và sẽ không hiện lại.':
      'Keep these recovery codes somewhere safe. Each works once if you lose your phone, and they will not be shown again.',
  'mã khôi phục': 'recovery codes', 'Sao chép tất cả': 'Copy all', 'Tôi đã lưu': 'I have saved them',
  // cài đặt
  'Xác nhận để bật ký bằng vân tay': 'Confirm to turn on fingerprint signing', 'Xác nhận để bật khóa ứng dụng': 'Confirm to turn on app lock',
  'Xác nhận để tắt khóa ứng dụng': 'Confirm to turn off app lock', 'Bảo mật thiết bị': 'Device security',
  'Ký duyệt bằng vân tay / khuôn mặt': 'Sign approvals with fingerprint / face',
  'Nhập mật khẩu một lần để bật; về sau chỉ cần xác nhận trên máy. Mật khẩu không được lưu trên máy.':
      'Enter your password once to turn on; afterwards just confirm on the device. The password is not stored on the device.',
  'Khóa ứng dụng': 'App lock', 'Yêu cầu xác nhận khi mở lại ứng dụng sau khi rời đi hơn 30 giây.': 'Asks you to confirm when you return after more than 30 seconds away.',
  'Máy chưa đặt khóa màn hình / vân tay nên chưa dùng được hai mục trên. Đặt trong Cài đặt của máy rồi quay lại.':
      'This device has no screen lock / fingerprint set, so the two options above are unavailable. Set one in the device settings and come back.',
  'Bản phát hành chặn chụp màn hình và ẩn nội dung khi xem danh sách ứng dụng gần đây.': 'The release build blocks screenshots and hides content in the recent apps list.',
  'Giao diện': 'Appearance', 'Theo máy': 'System', 'Ngôn ngữ': 'Language', 'Thông báo trên máy': 'Notifications on this device', 'Giờ yên lặng': 'Quiet hours',
  'Chỉ ẩn thông báo hiện trên màn hình máy; danh sách Thông báo trong ứng dụng vẫn đầy đủ.': 'Only hides pop-up notifications on this device; the in-app Notifications list stays complete.',
  'Nhập mật khẩu': 'Enter password',
  // ủy quyền
  'Đã thu hồi ủy quyền.': 'Delegation revoked.', 'Ủy quyền': 'Delegate', 'Chưa có ủy quyền nào.': 'No delegations yet.', 'Đã thu hồi': 'Revoked',
  'Đang hiệu lực': 'Active', 'Hết / chưa tới hạn': 'Expired / not started', 'Chọn người nhận ủy quyền.': 'Choose who receives the delegation.',
  'Ủy quyền phê duyệt': 'Delegate approval', 'Người nhận ủy quyền': 'Delegate to', 'Lý do (ví dụ: đi công tác)': 'Reason (e.g. business trip)',
  // cập nhật, ngoại tuyến
  'Cần cập nhật ứng dụng': 'App update required', 'Đã cập nhật – kiểm tra lại': 'Updated – check again',
  // khóa
  'Ứng dụng đang khóa': 'App locked', 'Xác nhận để tiếp tục xem chứng từ.': 'Confirm to keep viewing documents.', 'Mở khóa': 'Unlock',
  'Chưa xác nhận được. Thử lại hoặc đăng xuất.': 'Not confirmed. Try again or sign out.', 'Mở khóa eProcurement': 'Unlock eProcurement',
  // lỗi chung từ ứng dụng
  'Không tải được tệp – kiểm tra kết nối.': 'Could not download the file – check your connection.', 'Máy chủ không phản hồi.': 'The server did not respond.',
  'Máy chủ trả về dữ liệu không đọc được.': 'The server returned unreadable data.', 'Thử quá nhiều lần – đợi một phút.': 'Too many attempts – wait a minute.',
  'Không mở được tệp.': 'Could not open the file.',
  'Kho nhập': 'Receiving warehouse',
  // ảnh hàng nhận
  'Ảnh hàng nhận (tùy chọn)': 'Photos of received goods (optional)', 'Chụp ảnh': 'Take photo', 'Chọn ảnh': 'Choose photo', 'Đã đính kèm': 'Attached', 'ảnh': 'photo(s)',
  'ảnh chưa gửi được: đính kèm lại ở đơn hàng trên web.': 'photo(s) could not be sent: attach them again on the purchase order on the web.',
  'Không mở được camera hoặc thư viện ảnh. Kiểm tra quyền của ứng dụng.': 'Could not open the camera or photo library. Check the app permissions.',
  // nhận hàng bằng quét mã
  'Nhận hàng': 'Receive goods', 'Quét mã': 'Scan code', 'Quét mã đơn / hàng': 'Scan order / item code', 'Quét hàng': 'Scan items', 'Quét hàng nhận': 'Scan received items',
  'Nhập mã': 'Enter code', 'Tra mã': 'Look up', 'Đèn pin': 'Torch', 'Đã quét': 'Scanned',
  'Mã vạch, mã hàng hoặc số đơn hàng': 'Barcode, item code or order number',
  'Quét mã QR in trên đơn đặt hàng, hoặc mã vạch của hàng để mở đơn đang chờ mặt hàng đó.': 'Scan the QR code printed on the purchase order, or an item barcode to open the order waiting for it.',
  'Quét mã vạch từng sản phẩm: mỗi lần quét cộng 1 vào số nhận.': 'Scan each product barcode: every scan adds 1 to the received quantity.',
  'Chưa cấp quyền dùng camera. Cấp quyền trong Cài đặt của máy hoặc bấm nhập mã.': 'Camera permission not granted. Allow it in the device settings or tap Enter code.',
  'Không mở được camera. Bấm nhập mã để tiếp tục.': 'Could not open the camera. Tap Enter code to continue.',
  'Không có đơn nào đang chờ nhận mặt hàng này.': 'No order is waiting to receive this item.',
  'Mặt hàng có ở nhiều đơn': 'This item is on several orders', 'Quét mã QR của đơn trước.': 'Scan the order QR code first.',
  'Số đơn hoặc nhà cung cấp': 'Order number or vendor', 'Trễ hạn giao': 'Late delivery', 'Hạn giao': 'Due', 'dòng còn thiếu': 'lines outstanding',
  'Không có đơn nào đang chờ nhận hàng.': 'No orders are waiting to be received.', 'Tài khoản này không lập phiếu nhận hàng.': 'This account cannot create goods receipts.',
  'Nhận hàng: quét mã QR trên đơn và mã vạch hàng': 'Receive goods: scan the order QR and item barcodes',
  'Hàng cần nhận': 'Items to receive', 'Số phiếu giao hàng của NCC': 'Vendor delivery note no.', 'Ghi chú phiếu nhận': 'Receipt note', 'Ghi chú dòng': 'Line note',
  'Đặt': 'Ordered', 'đã nhận': 'received', 'còn': 'remaining', 'Nhận hết': 'Receive all', 'Quá số còn lại': 'Over the remaining quantity',
  'Chi tiết: không đạt, số lô, hạn dùng, serial': 'Details: rejected, lot, expiry, serial', 'Số lượng không đạt (trả NCC)': 'Rejected quantity (return to vendor)',
  'Số lô': 'Lot no.', 'Hạn dùng': 'Expiry date', 'Số serial (mỗi dòng một số)': 'Serial numbers (one per line)',
  'Nhập hoặc quét số lượng nhận': 'Enter or scan received quantities', 'Lập phiếu nhận': 'Create goods receipt', 'dòng': 'lines',
  'Kiểm tra lại': 'Review', 'Xác nhận nhận hàng': 'Confirm receipt', 'không đạt': 'rejected',
  'đã đủ số lượng còn lại': 'the remaining quantity is already complete',
  'Đây là mã QR của đơn này – hãy quét mã vạch hàng.': 'This is the QR code of this order – scan the item barcodes.', 'Đây là mã của đơn khác.': 'This is the code of another order.',
  'không có trong đơn này hoặc đã nhận đủ.': 'is not on this order or is already fully received.',
  // kiểm kê
  'thao tác chờ gửi': 'pending actions',
  'thao tác bị từ chối': 'rejected actions',
  'Chờ gửi': 'Pending',
  'Đang chờ gửi': 'Waiting to send',
  'Không có thao tác nào chờ gửi.': 'Nothing is waiting to be sent.',
  'Gửi ngay': 'Send now',
  'Bị từ chối khi gửi lại': 'Rejected when resent',
  'Máy chủ không nhận các thao tác này (ví dụ đã có người xử lý, hết hàng). Làm lại trên ứng dụng hoặc web nếu cần.': 'The server did not accept these actions (for example someone already handled them, or stock ran out). Redo them in the app or on the web if needed.',
  'Đã xem, xóa danh sách': 'Seen – clear the list',
  'Đã gửi': 'Sent',
  'thao tác.': 'actions.',
  'Chưa kết nối được máy chủ – sẽ tự thử lại.': 'Cannot reach the server yet – will retry automatically.',
  'Mất mạng: đã lưu, sẽ tự gửi khi có mạng (xem ở «Chờ gửi»).': 'Offline: saved, it will be sent automatically when you are back online (see “Pending”).',
  'Ảnh chưa gửi: đính kèm lại ở đơn hàng trên web khi có mạng.': 'Photos not sent: attach them to the order on the web when online.',
  'Gửi kết quả kiểm kê': 'Submit stocktake',
  'lô khác lô đã ghi trên dòng': 'a different lot from the one on this line',
  'Lập phiếu nhận riêng cho lô này.': 'Create a separate receipt for this lot.',
  'Đã đăng xuất trước khi gửi – thao tác chưa được gửi.': 'Signed out before sending – the action was not sent.',
  'Xuất kho theo phiếu': 'Issue stock for requests',
  'Không có phiếu nào chờ xuất kho.': 'No requests are waiting to be issued.',
  'cần ngày': 'needed',
  'Xuất kho theo phiếu này?': 'Issue stock for this request?',
  'Tồn kho sẽ giảm ngay.': 'Stock is reduced immediately.',
  'Xuất kho': 'Issue stock',
  'SL xuất': 'Qty issued',
  'Lô xuất': 'Lot issued',
  'Tự chọn theo hạn dùng': 'Automatic, by expiry date',
  'Không ghi lô': 'Do not record a lot',
  'hết hạn': 'expired',
  'Lô': 'Lot',
  'Yêu cầu cấp phát': 'Stock requests',
  'Lập yêu cầu cấp phát': 'New stock request',
  'Bạn chưa có yêu cầu cấp phát nào.': 'You have no stock requests yet.',
  'Hủy yêu cầu': 'Cancel request',
  'Lý do hủy': 'Reason',
  'Đóng': 'Close',
  'mặt hàng': 'items',
  'Nhập số lượng cho ít nhất một mặt hàng.': 'Enter a quantity for at least one item.',
  'Gửi yêu cầu': 'Submit request',
  'Kho': 'Warehouse',
  'Ngày cần': 'Needed by',
  'Mã hoặc tên hàng': 'Item code or name',
  'Không có mặt hàng phù hợp.': 'No matching item.',
  'kho còn': 'in stock',
  'Xin': 'Qty',
  'Cấp phát': 'Stock request',
  'Đã duyệt – chờ xuất kho': 'Approved – awaiting issue',
  'Chờ trưởng bộ phận duyệt': 'Awaiting department head',
  'Đã xuất kho': 'Issued',
  'Bị từ chối': 'Rejected',
  'Đã hủy': 'Cancelled',
  'Đã khôi phục số đếm chưa lưu từ lần trước.': 'Restored unsaved counts from last time.',
  'Chuyển kho': 'Stock transfer',
  'Quét hàng chuyển kho': 'Scan items to transfer',
  'Mỗi lần quét cộng 1. Có thể sửa số trước khi lập phiếu.': 'Each scan adds 1. You can edit quantities before creating the transfer.',
  'số lượng không hợp lệ': 'invalid quantity',
  'Kho đi': 'From warehouse',
  'Kho đến': 'To warehouse',
  'Quét mã hàng cần chuyển.': 'Scan the items to transfer.',
  'tồn kho đi': 'stock at source',
  'Lập phiếu chuyển kho': 'Create transfer',
  'Kho đi và kho đến phải khác nhau.': 'The source and destination must differ.',
  'Kiểm kê kho': 'Stocktake',
  'Tài khoản này không kiểm kê kho.': 'This account does not count stock.',
  'đã đếm': 'counted',
  'Không có đợt kiểm kê nào đang mở.': 'No stocktake is open.',
  'Mở đợt kiểm kê mới': 'Start a new stocktake',
  'Gồm cả hàng tồn bằng 0': 'Include items with zero stock',
  'Mở đợt kiểm kê': 'Start stocktake',
  'Quét hàng đang đếm': 'Scan items being counted',
  'Mỗi lần quét cộng 1 vào số đếm. Hàng ngoài danh sách được thêm vào đợt.': 'Each scan adds 1 to the count. Items not on the list are added.',
  'Không tìm thấy mặt hàng có mã này.': 'No item has this code.',
  'số đếm không hợp lệ': 'invalid count',
  'Gửi kết quả kiểm kê?': 'Submit the stocktake?',
  'Hàng chưa đếm sẽ không được điều chỉnh.': 'Uncounted items will not be adjusted.',
  'Hoàn tất và gửi duyệt': 'Finish and submit',
  'Lưu số đếm': 'Save counts',
  'Đếm': 'Count',
  'Đang đếm': 'Counting',

  // trạng thái từ máy chủ (khi máy chủ chưa dịch)
  'Chờ Giám đốc duyệt': 'Awaiting Director approval',
};
