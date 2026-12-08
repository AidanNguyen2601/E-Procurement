import 'dart:async';
import 'dart:math';

import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:workmanager/workmanager.dart';

import 'api.dart';

/// Hiện thông báo trên máy và hẹn kiểm tra khi ứng dụng đã đóng.
/// Không dùng dịch vụ đẩy bên ngoài: máy tự hỏi máy chủ.
abstract class Alerts {
  Future<void> start();
  Future<void> stop();
  Future<void> show(int id, String title, String? body);
}

/// Không làm gì (kiểm thử, nền tảng khác Android).
class NoAlerts implements Alerts {
  const NoAlerts();
  @override
  Future<void> start() async {}
  @override
  Future<void> stop() async {}
  @override
  Future<void> show(int id, String title, String? body) async {}
}

const _task = 'eproc.notifications';

class DeviceAlerts implements Alerts {
  final _plugin = FlutterLocalNotificationsPlugin();
  bool _ready = false;

  bool get _android => defaultTargetPlatform == TargetPlatform.android;

  Future<void> _init() async {
    if (_ready || !_android) return;
    await _plugin.initialize(
        settings: const InitializationSettings(android: AndroidInitializationSettings('@mipmap/ic_launcher')));
    _ready = true;
  }

  @override
  Future<void> start() async {
    if (!_android) return;
    await _init();
    await _plugin
        .resolvePlatformSpecificImplementation<AndroidFlutterLocalNotificationsPlugin>()
        ?.requestNotificationsPermission();
    await Workmanager().initialize(checkInBackground);
    // 15 phút là chu kỳ ngắn nhất Android cho phép; hệ điều hành có thể hoãn thêm để tiết kiệm pin
    await Workmanager().registerPeriodicTask(_task, _task,
        frequency: const Duration(minutes: 15),
        constraints: Constraints(networkType: NetworkType.connected),
        existingWorkPolicy: ExistingPeriodicWorkPolicy.keep);
  }

  @override
  Future<void> stop() async {
    if (!_android) return;
    await Workmanager().cancelByUniqueName(_task);
  }

  @override
  Future<void> show(int id, String title, String? body) async {
    if (!_android) return;
    await _init();
    await _plugin.show(
        id: id,
        title: title,
        body: body,
        notificationDetails: const NotificationDetails(
            android: AndroidNotificationDetails('eproc', 'Thông báo mua sắm',
                importance: Importance.high, priority: Priority.high)));
  }
}

/// Chạy trong tiến trình nền của Android khi ứng dụng không mở.
@pragma('vm:entry-point')
void checkInBackground() {
  Workmanager().executeTask((task, data) async {
    try {
      final api = Api(store: const SecureSessionStore());
      await api.restore();
      if (api.signedIn) await NotificationPoller(api, DeviceAlerts()).poll();
    } catch (e) {
      // mất mạng, máy chủ tắt: lần sau thử lại. Ghi log vì Android vẫn coi tác vụ là thành công
      debugPrint('eproc: kiểm tra thông báo nền thất bại: $e');
    }
    return true;
  });
}

/// Lấy thông báo mới từ máy chủ và hiện trên máy, mỗi thông báo một lần.
class NotificationPoller {
  NotificationPoller(this.api, this.alerts);
  final Api api;
  final Alerts alerts;

  static const lastKey = 'lastNotification';
  static const maxAtOnce = 3;

  /// Trả về số thông báo mới.
  Future<int> poll() async {
    final all = await api.list('notifications');
    final newest = all.fold<int>(0, (m, n) => max(m, n['id'] as int));
    final last = int.tryParse(await api.store.read(lastKey) ?? '');
    // lần đầu sau khi đăng nhập: chỉ ghi mốc, không dội lại thông báo cũ
    if (last == null) {
      await api.store.write(lastKey, '$newest');
      return 0;
    }
    final fresh = all.where((n) => (n['id'] as int) > last && n['read'] != true).toList()
      ..sort((a, b) => (a['id'] as int).compareTo(b['id'] as int));
    if (newest > last) await api.store.write(lastKey, '$newest');
    if (fresh.length > maxAtOnce) {
      await alerts.show(0, 'eProcurement', 'Bạn có ${fresh.length} thông báo mới.');
    } else {
      for (final n in fresh) {
        await alerts.show(n['id'] as int, n['title'] as String, n['message'] as String?);
      }
    }
    return fresh.length;
  }
}
