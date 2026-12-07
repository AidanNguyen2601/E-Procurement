import 'dart:async';
import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:http/http.dart' as http;

/// Địa chỉ mặc định: trong giả lập Android, 10.0.2.2 là máy tính đang chạy giả lập.
const defaultServer = 'http://10.0.2.2:8110';

class ApiException implements Exception {
  ApiException(this.status, this.message, {this.needCode = false, this.mustChange = false});
  final int status;
  final String message;
  final bool needCode;
  final bool mustChange;
  @override
  String toString() => message;
}

/// Nơi giữ mã đăng nhập giữa các lần mở ứng dụng.
abstract class SessionStore {
  Future<String?> read(String key);
  Future<void> write(String key, String? value);
}

class SecureSessionStore implements SessionStore {
  const SecureSessionStore();
  static const _storage = FlutterSecureStorage();
  @override
  Future<String?> read(String key) => _storage.read(key: key);
  @override
  Future<void> write(String key, String? value) =>
      value == null ? _storage.delete(key: key) : _storage.write(key: key, value: value);
}

class MemorySessionStore implements SessionStore {
  final _values = <String, String>{};
  @override
  Future<String?> read(String key) async => _values[key];
  @override
  Future<void> write(String key, String? value) async {
    if (value == null) {
      _values.remove(key);
    } else {
      _values[key] = value;
    }
  }
}

class Api {
  Api({required this.store, http.Client? client}) : _client = client ?? http.Client();

  final SessionStore store;
  final http.Client _client;

  String server = defaultServer;
  String? _token;

  /// Pháp nhân đang chọn (id hoặc "all"); null = mặc định của tài khoản.
  String? entity;

  /// Được gọi khi máy chủ không còn chấp nhận phiên.
  void Function(String message)? onSignedOut;

  bool get signedIn => _token != null;

  Future<void> restore() async {
    server = await store.read('server') ?? defaultServer;
    _token = await store.read('token');
  }

  Future<void> login(String serverUrl, String username, String password, {String? code}) async {
    server = serverUrl.trim().replaceAll(RegExp(r'/+$'), '');
    final data = await _send('POST', 'auth/login',
        body: {'username': username.trim(), 'password': password, 'code': code, 'device': 'Flutter'}, anonymous: true);
    _token = data['token'] as String;
    entity = null;
    await store.write('server', server);
    await store.write('token', _token);
  }

  Future<void> logout() async {
    try {
      await _send('POST', 'auth/logout');
    } on ApiException {
      // không liên lạc được thì vẫn đăng xuất trên máy
    }
    await forget();
  }

  /// Xóa phiên trên máy.
  Future<void> forget() async {
    _token = null;
    entity = null;
    await store.write('token', null);
    await store.write('lastNotification', null);
  }

  Future<Map<String, dynamic>> object(String path) async => await _send('GET', path) as Map<String, dynamic>;

  Future<List<Map<String, dynamic>>> list(String path) async =>
      (await _send('GET', path) as List).cast<Map<String, dynamic>>();

  /// Đường dẫn của một chứng từ theo loại.
  static String documentPath(String type, int id) => switch (type) {
        'pr' => 'purchase-requests/$id',
        'po' => 'purchase-orders/$id',
        _ => 'documents/$type/$id',
      };

  /// Duyệt hoặc từ chối; trả về thông báo kết quả.
  Future<String> decide(String type, int id, {required bool approve, String? comment, String? password}) async {
    final data = await _send('POST', '${documentPath(type, id)}/decision',
        body: {'approve': approve, 'comment': comment, 'password': password});
    return data['message'] as String;
  }

  /// Lưu đề nghị; trả về {id, message, submitted}.
  Future<Map<String, dynamic>> saveRequest(Map<String, dynamic> request) async =>
      await _send('POST', 'purchase-requests', body: request) as Map<String, dynamic>;

  /// Đổi mật khẩu bằng mật khẩu hiện tại (dùng được cả khi chưa đăng nhập). Máy chủ thu hồi mọi phiên cũ.
  Future<void> changePassword(String serverUrl, String username, String current, String next, {String? code}) async {
    server = serverUrl.trim().replaceAll(RegExp(r'/+$'), '');
    await _send('POST', 'auth/password',
        body: {'username': username.trim(), 'currentPassword': current, 'newPassword': next, 'code': code},
        anonymous: true);
    await forget();
  }

  Future<void> markRead(int id) => _send('POST', 'notifications/$id/read');

  Future<dynamic> _send(String method, String path, {Map<String, dynamic>? body, bool anonymous = false}) async {
    final http.Response response;
    try {
      final request = http.Request(method, Uri.parse('$server/api/mobile/$path'));
      request.headers['Accept'] = 'application/json';
      if (!anonymous && _token != null) request.headers['Authorization'] = 'Bearer $_token';
      if (entity != null) request.headers['X-Entity'] = entity!;
      if (body != null) {
        request.headers['Content-Type'] = 'application/json; charset=utf-8';
        request.body = jsonEncode(body);
      }
      response = await http.Response.fromStream(await _client.send(request).timeout(const Duration(seconds: 20)));
    } on TimeoutException {
      throw ApiException(0, 'Máy chủ không phản hồi.');
    } catch (_) {
      throw ApiException(0, 'Không kết nối được máy chủ $server.');
    }

    dynamic data;
    try {
      data = response.body.isEmpty ? null : jsonDecode(utf8.decode(response.bodyBytes));
    } on FormatException {
      data = null;
    }
    if (response.statusCode >= 200 && response.statusCode < 300) {
      if (data == null) throw ApiException(response.statusCode, 'Máy chủ trả về dữ liệu không đọc được.');
      return data;
    }

    final error = data is Map ? data['error'] as String? : null;
    final message = error ??
        (response.statusCode == 429 ? 'Thử quá nhiều lần – đợi một phút.' : 'Lỗi máy chủ (${response.statusCode}).');
    if (response.statusCode == 401 && !anonymous) {
      await forget();
      onSignedOut?.call(message);
    }
    throw ApiException(response.statusCode, message,
        needCode: data is Map && data['needCode'] == true, mustChange: data is Map && data['mustChange'] == true);
  }
}
