import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';

import 'api.dart';

/// Lấy mã thiết bị nhận thông báo đẩy từ thông số Firebase của máy chủ; null nếu không lấy được (chưa cấp quyền, máy không có dịch vụ Google…).
typedef PushTokenSource = Future<String?> Function(Map<String, dynamic> config);

Future<String?> firebaseToken(Map<String, dynamic> config) async {
  if (Firebase.apps.isEmpty) {
    await Firebase.initializeApp(
      options: FirebaseOptions(
        apiKey: config['apiKey'] as String,
        appId: config['appId'] as String,
        messagingSenderId: config['senderId'] as String,
        projectId: config['projectId'] as String,
      ),
    );
  }
  await FirebaseMessaging.instance.requestPermission();
  // ignore: deprecated_member_use
  return FirebaseMessaging.instance.getToken();
}

/// Đăng ký nhận thông báo đẩy sau khi đăng nhập. Máy chủ chưa bật hay có lỗi thì bỏ qua: ứng dụng vẫn tự kiểm tra định kỳ như trước.
Future<void> registerPush(Api api, [PushTokenSource source = firebaseToken]) async {
  try {
    final config = await api.object('push/config', cache: false);
    if (config['enabled'] != true) return;
    final token = await source(config);
    if (token == null || token.isEmpty) return;
    await api.post('push/token', body: {'token': token});
  } catch (_) {
    // không để lỗi thông báo đẩy ảnh hưởng việc dùng ứng dụng
  }
}
