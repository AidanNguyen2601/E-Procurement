import 'dart:async';
import 'dart:convert';

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';

import 'alerts.dart';
import 'api.dart';

/// Lấy mã thiết bị nhận thông báo đẩy từ thông số Firebase của máy chủ; null nếu không lấy được (chưa cấp quyền, máy không có dịch vụ Google…).
typedef PushTokenSource = Future<String?> Function(Map<String, dynamic> config);

/// Khóa lưu thông số Firebase trên máy (để tiến trình nền khởi tạo lại được khi ứng dụng đang đóng)
const pushConfigKey = 'pushConfig';

Future<void> _initFirebase(Map<String, dynamic> config) async {
  if (Firebase.apps.isNotEmpty) return;
  await Firebase.initializeApp(
    options: FirebaseOptions(
      apiKey: config['apiKey'] as String,
      appId: config['appId'] as String,
      messagingSenderId: config['senderId'] as String,
      projectId: config['projectId'] as String,
    ),
  );
}

Future<String?> firebaseToken(Map<String, dynamic> config) async {
  await _initFirebase(config);
  FirebaseMessaging.onBackgroundMessage(pushInBackground);
  await FirebaseMessaging.instance.requestPermission();
  // ignore: deprecated_member_use
  return FirebaseMessaging.instance.getToken();
}

/// Tin đẩy chỉ là tín hiệu "có thông báo mới" (không chứa tiêu đề / nội dung): lấy thông báo từ máy chủ
/// như lần kiểm tra định kỳ, nên tôn trọng tùy chọn nhóm / giờ yên lặng, không hiện trùng và bấm vào mở đúng hồ sơ.
@pragma('vm:entry-point')
Future<void> pushInBackground(RemoteMessage message) async {
  try {
    const store = SecureSessionStore();
    final saved = await store.read(pushConfigKey);
    if (saved == null) return;
    await _initFirebase(jsonDecode(saved) as Map<String, dynamic>);
    final api = Api(store: store);
    await api.restore();
    if (api.signedIn) await NotificationPoller(api, DeviceAlerts()).poll();
  } catch (e) {
    debugPrint('eproc: xử lý tin đẩy thất bại: $e');
  }
}

/// Tin đẩy tới khi ứng dụng đang mở (để kiểm tra thông báo ngay thay vì chờ chu kỳ)
Stream<void> pushArrivals() {
  try {
    if (Firebase.apps.isEmpty) return const Stream.empty();
    return FirebaseMessaging.onMessage.map((_) {});
  } catch (_) {
    return const Stream.empty();
  }
}

/// Đăng ký nhận thông báo đẩy sau khi đăng nhập. Trả về true nếu đã đăng ký.
/// Máy chủ chưa bật hay có lỗi thì bỏ qua: ứng dụng vẫn tự kiểm tra định kỳ như trước.
Future<bool> registerPush(Api api, [PushTokenSource source = firebaseToken]) async {
  try {
    final config = await api.object('push/config', cache: false);
    if (config['enabled'] != true) return false;
    await api.store.write(pushConfigKey, jsonEncode(config));
    final token = await source(config);
    if (token == null || token.isEmpty) return false;
    await api.post('push/token', body: {'token': token});
    return true;
  } catch (_) {
    // không để lỗi thông báo đẩy ảnh hưởng việc dùng ứng dụng
    return false;
  }
}
