import 'dart:async';
import 'dart:convert';
import 'dart:math';

import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:http/http.dart' as http;

import 'device_security.dart';
import 'l10n.dart';
import 'version.dart';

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

/// Nơi giữ mã đăng nhập và dữ liệu đã tải gần nhất giữa các lần mở ứng dụng.
abstract class SessionStore {
  Future<String?> read(String key);
  Future<void> write(String key, String? value);

  /// Xóa mọi khóa bắt đầu bằng [prefix].
  Future<void> removeWithPrefix(String prefix);
}

class SecureSessionStore implements SessionStore {
  const SecureSessionStore();
  static const _storage = FlutterSecureStorage();
  @override
  Future<String?> read(String key) => _storage.read(key: key);
  @override
  Future<void> write(String key, String? value) =>
      value == null ? _storage.delete(key: key) : _storage.write(key: key, value: value);
  @override
  Future<void> removeWithPrefix(String prefix) async {
    for (final key in (await _storage.readAll()).keys.where((k) => k.startsWith(prefix))) {
      await _storage.delete(key: key);
    }
  }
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

  @override
  Future<void> removeWithPrefix(String prefix) async => _values.removeWhere((k, _) => k.startsWith(prefix));
}

class Api {
  Api({required this.store, http.Client? client, this.biometrics = const NoBiometrics()}) : _client = client ?? http.Client();

  final SessionStore store;
  final Biometrics biometrics;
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
    lockEnabled.value = await pref('lock') == '1';
    themeMode.value = await pref('theme') ?? 'system';
    language.value = await pref('lang') ?? 'vi';
    Lang.en = language.value == 'en';
  }

  // ---- tùy chọn trên máy (giữ lại sau khi đăng xuất vì thuộc về thiết bị, không phải tài khoản)
  Future<String?> pref(String key) => store.read('pref:$key');
  Future<void> setPref(String key, String? value) => store.write('pref:$key', value);

  /// Giao diện: 'system' (theo máy) | 'light' | 'dark'.
  final themeMode = ValueNotifier<String>('system');

  /// Ngôn ngữ giao diện: 'vi' | 'en'. Gửi kèm mọi yêu cầu để máy chủ trả thông báo bằng đúng ngôn ngữ.
  final language = ValueNotifier<String>('vi');
  Future<void> setLanguage(String code) async {
    await setPref('lang', code == 'vi' ? null : code);
    Lang.en = code == 'en';
    language.value = code;
  }
  Future<void> setTheme(String mode) async {
    await setPref('theme', mode == 'system' ? null : mode);
    themeMode.value = mode;
  }

  /// Khóa ứng dụng (vân tay / mã máy) khi quay lại sau khi rời đi.
  final lockEnabled = ValueNotifier<bool>(false);
  Future<void> setLock(bool on) async {
    await setPref('lock', on ? '1' : null);
    lockEnabled.value = on;
  }

  // ---- ký duyệt bằng vân tay / khuôn mặt: máy chủ cấp một khóa ký cho thiết bị sau khi nhập mật khẩu một lần;
  // khóa nằm trong kho bảo mật của máy, chỉ lấy ra sau khi xác nhận sinh trắc học. Mật khẩu không được lưu.
  Future<bool> hasSigningKey() async => await store.read('signKey') != null;

  Future<void> enableBiometricSigning(String password) async {
    final data = await _send('POST', 'auth/signing-key', body: {'password': password});
    await store.write('signKey', data['key'] as String);
  }

  Future<void> disableBiometricSigning() async {
    try {
      await _send('POST', 'auth/signing-key/clear');
    } on ApiException {
      // máy chủ không liên lạc được thì vẫn bỏ khóa trên máy
    }
    await store.write('signKey', null);
  }

  /// Hỏi vân tay / khuôn mặt rồi trả khóa ký; null nếu không có khóa hoặc không xác nhận được.
  Future<String?> unlockSigningKey(String reason) async {
    final key = await store.read('signKey');
    if (key == null || !await biometrics.confirm(reason)) return null;
    return key;
  }

  /// Máy chủ báo khóa không còn hiệu lực (phiên bị thu hồi…): bỏ khóa trên máy để quay lại nhập mật khẩu.
  Future<void> dropSigningKey() => store.write('signKey', null);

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

  /// Có giá trị khi đang hiển thị dữ liệu đã lưu (mất mạng): thời điểm dữ liệu đó được tải.
  final staleSince = ValueNotifier<DateTime?>(null);

  static const _cachePrefix = 'cache:';
  static const _cacheLimit = 200 * 1024;

  /// Xóa phiên trên máy.
  Future<void> forget() async {
    // thao tác chờ gửi thuộc người vừa đăng xuất: không gửi dưới tài khoản khác, chuyển sang danh sách bị từ chối để người dùng biết
    final pending = await _readList(outboxKey);
    if (pending.isNotEmpty) {
      final failed = await _readList(outboxFailedKey);
      failed.addAll(pending.map((i) => {...i, 'error': 'Đã đăng xuất trước khi gửi – thao tác chưa được gửi.', 'failedAt': DateTime.now().toIso8601String()}));
      await _writeList(outboxFailedKey, failed);
      await _writeList(outboxKey, []);
    }
    _token = null;
    entity = null;
    staleSince.value = null;
    await store.write('token', null);
    await store.write('lastNotification', null);
    await store.write('signKey', null);
    await store.removeWithPrefix(_cachePrefix); // dữ liệu nghiệp vụ không ở lại máy sau khi đăng xuất
  }

  /// GET có bộ nhớ đệm: thành công thì lưu lại; mất mạng thì trả bản đã lưu gần nhất (nếu có) và bật [staleSince].
  Future<dynamic> get(String path, {bool cache = true}) async {
    final key = '$_cachePrefix${entity ?? ''}|$path';
    try {
      final data = await _send('GET', path);
      staleSince.value = null;
      if (cache) {
        final text = jsonEncode({'at': DateTime.now().toIso8601String(), 'data': data});
        if (text.length <= _cacheLimit) unawaited(store.write(key, text));
      }
      return data;
    } on ApiException catch (e) {
      if (e.status != 0 || !cache) rethrow;
      final saved = await store.read(key);
      if (saved == null) rethrow;
      final entry = jsonDecode(saved) as Map<String, dynamic>;
      staleSince.value = DateTime.tryParse(entry['at'] as String? ?? '');
      return entry['data'];
    }
  }

  Future<Map<String, dynamic>> object(String path, {bool cache = true}) async =>
      await get(path, cache: cache) as Map<String, dynamic>;

  Future<List<Map<String, dynamic>>> list(String path, {bool cache = true}) async =>
      (await get(path, cache: cache) as List).cast<Map<String, dynamic>>();

  // ---- thiết bị đăng nhập, xác thực hai lớp, tệp đính kèm
  Future<List<Map<String, dynamic>>> sessions() => list('sessions', cache: false);
  Future<void> revokeSession(int id) => _send('POST', 'sessions/$id/revoke');
  Future<Map<String, dynamic>> twoFactorStatus() => object('auth/2fa', cache: false);
  Future<Map<String, dynamic>> startTwoFactor() async => await _send('POST', 'auth/2fa/start') as Map<String, dynamic>;
  Future<List<String>> confirmTwoFactor(String code) async =>
      ((await _send('POST', 'auth/2fa/confirm', body: {'code': code}))['recoveryCodes'] as List).cast<String>();
  Future<void> disableTwoFactor(String password, String code) =>
      _send('POST', 'auth/2fa/disable', body: {'password': password, 'code': code});
  Future<List<Map<String, dynamic>>> attachments(String type, int id) => list('attachments?type=$type&id=$id');

  /// Tải nội dung một tệp đính kèm.
  Future<Uint8List> download(int attachmentId) async {
    final http.Response response;
    try {
      final request = http.Request('GET', Uri.parse('$server/api/mobile/attachments/$attachmentId/download'));
      request.headers['Authorization'] = 'Bearer $_token';
      if (entity != null) request.headers['X-Entity'] = entity!;
      response = await http.Response.fromStream(await _client.send(request).timeout(const Duration(seconds: 60)));
    } catch (_) {
      throw ApiException(0, 'Không tải được tệp – kiểm tra kết nối.');
    }
    if (response.statusCode != 200) {
      throw ApiException(response.statusCode, 'Không tải được tệp (${response.statusCode}).');
    }
    return response.bodyBytes;
  }

  /// Đường dẫn của một chứng từ theo loại.
  static String documentPath(String type, int id) => switch (type) {
        'pr' => 'purchase-requests/$id',
        'po' => 'purchase-orders/$id',
        _ => 'documents/$type/$id',
      };

  /// Duyệt hoặc từ chối; trả về thông báo kết quả.
  Future<String> decide(String type, int id,
      {required bool approve, String? comment, String? password, String? signKey}) async {
    final data = await _send('POST', '${documentPath(type, id)}/decision',
        body: {'approve': approve, 'comment': comment, 'password': password, 'signKey': signKey});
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

  /// POST tùy ý; trả về phần thân JSON.
  Future<dynamic> post(String path, {Map<String, dynamic>? body}) => _send('POST', path, body: body ?? {});

  // ---- hàng chờ gửi khi mất mạng
  static const outboxKey = 'outbox', outboxFailedKey = 'outboxFailed';

  /// Số thao tác đang chờ gửi; số thao tác máy chủ đã từ chối khi gửi lại (cần người dùng xem)
  final outboxCount = ValueNotifier<int>(0);
  final outboxFailed = ValueNotifier<int>(0);

  static String _newKey() {
    final r = Random.secure();
    return List.generate(16, (_) => r.nextInt(256).toRadixString(16).padLeft(2, '0')).join();
  }

  Future<List<Map<String, dynamic>>> _readList(String key) async =>
      ((jsonDecode(await store.read(key) ?? '[]') as List).cast<Map<String, dynamic>>());

  Future<void> _writeList(String key, List<Map<String, dynamic>> list) async {
    await store.write(key, list.isEmpty ? null : jsonEncode(list));
    if (key == outboxKey) outboxCount.value = list.length;
    if (key == outboxFailedKey) outboxFailed.value = list.length;
  }

  /// Gửi một thao tác ghi kèm mã định danh (máy chủ không tạo trùng khi gửi lại). Mất mạng: giữ vào hàng chờ, trả về null.
  /// [label] là mô tả ngắn để hiện trong danh sách chờ gửi.
  Future<Map<String, dynamic>?> submit(String path, Map<String, dynamic> body, {required String label}) async {
    final key = _newKey();
    try {
      return await _send('POST', path, body: body, idempotencyKey: key) as Map<String, dynamic>;
    } on ApiException catch (e) {
      if (e.status != 0) rethrow;
      final list = await _readList(outboxKey);
      list.add({'key': key, 'path': path, 'body': body, 'label': label, 'at': DateTime.now().toIso8601String()});
      await _writeList(outboxKey, list);
      return null;
    }
  }

  Future<List<Map<String, dynamic>>> outbox() => _readList(outboxKey);
  Future<List<Map<String, dynamic>>> failedOutbox() => _readList(outboxFailedKey);

  Future<void> loadOutboxCounts() async {
    outboxCount.value = (await _readList(outboxKey)).length;
    outboxFailed.value = (await _readList(outboxFailedKey)).length;
  }

  Future<void> clearFailedOutbox() => _writeList(outboxFailedKey, []);

  bool _flushing = false;

  /// Gửi lần lượt các thao tác đang chờ (đúng thứ tự). Còn mất mạng thì dừng, giữ nguyên phần còn lại.
  /// Máy chủ từ chối (đã có người xử lý, hết hàng…) thì chuyển sang danh sách lỗi kèm lý do. Trả về số thao tác đã gửi được.
  Future<int> flushOutbox() async {
    if (_flushing || !signedIn) return 0;
    _flushing = true;
    var sent = 0;
    try {
      while (true) {
        final list = await _readList(outboxKey);
        if (list.isEmpty) break;
        final item = list.first;
        try {
          await _send('POST', item['path'] as String, body: (item['body'] as Map).cast<String, dynamic>(), idempotencyKey: item['key'] as String);
          sent++;
        } on ApiException catch (e) {
          if (e.status == 0 || e.status == 401 || e.status == 429 || e.status >= 500) break;   // thử lại lần sau
          final failed = await _readList(outboxFailedKey);
          failed.add({...item, 'error': e.message, 'failedAt': DateTime.now().toIso8601String()});
          await _writeList(outboxFailedKey, failed);
        }
        final rest = await _readList(outboxKey);
        if (rest.isNotEmpty && rest.first['key'] == item['key']) rest.removeAt(0);
        await _writeList(outboxKey, rest);
      }
    } finally {
      _flushing = false;
    }
    return sent;
  }

  /// Hỏi máy chủ phiên bản tối thiểu / mới nhất; null nếu không liên lạc được (không chặn người dùng).
  Future<VersionStatus?> checkVersion() async {
    try {
      final d = await _send('GET', 'version', anonymous: true) as Map<String, dynamic>;
      return VersionStatus(min: d['min'] as String?, latest: d['latest'] as String?, url: d['url'] as String?);
    } on ApiException {
      return null;
    }
  }

  final _reported = <String>{};

  /// Gửi lỗi không lường trước về máy chủ của chính tổ chức (không qua dịch vụ ngoài). Lỗi mạng và lỗi API đã được xử lý nên không gửi.
  /// Mỗi lỗi một lần mỗi lần mở ứng dụng, tối đa 10 lỗi; không bao giờ làm hỏng ứng dụng.
  Future<void> reportError(Object error, StackTrace? stack) async {
    if (error is ApiException || !signedIn || _reported.length >= 10) return;
    final text = '$error';
    final message = text.length > 500 ? text.substring(0, 500) : text;
    if (!_reported.add(message)) return;
    try {
      await _send('POST', 'errors', body: {
        'version': appVersion,
        'device': 'Flutter ${defaultTargetPlatform.name}',
        'message': message,
        'stack': stack?.toString(),
      });
    } catch (_) {
      // báo lỗi thất bại thì thôi
    }
  }

  Future<void> markRead(int id) => _send('POST', 'notifications/$id/read');

  /// Tải một tệp lên (multipart, trường "file"); trả về nội dung JSON của máy chủ
  Future<Map<String, dynamic>> upload(String path, String fileName, List<int> bytes) async {
    final http.Response response;
    try {
      final request = http.MultipartRequest('POST', Uri.parse('$server/api/mobile/$path'));
      request.headers['Accept'] = 'application/json';
      request.headers['Accept-Language'] = language.value;
      if (_token != null) request.headers['Authorization'] = 'Bearer $_token';
      if (entity != null) request.headers['X-Entity'] = entity!;
      request.files.add(http.MultipartFile.fromBytes('file', bytes, filename: fileName));
      response = await http.Response.fromStream(await _client.send(request).timeout(const Duration(seconds: 60)));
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
    if (response.statusCode >= 200 && response.statusCode < 300 && data is Map<String, dynamic>) return data;
    throw ApiException(response.statusCode, (data is Map ? data['error'] as String? : null) ?? 'Lỗi máy chủ (${response.statusCode}).');
  }

  Future<dynamic> _send(String method, String path, {Map<String, dynamic>? body, bool anonymous = false, String? idempotencyKey}) async {
    final http.Response response;
    try {
      final request = http.Request(method, Uri.parse('$server/api/mobile/$path'));
      request.headers['Accept'] = 'application/json';
      request.headers['Accept-Language'] = language.value;
      if (!anonymous && _token != null) request.headers['Authorization'] = 'Bearer $_token';
      if (idempotencyKey != null) request.headers['Idempotency-Key'] = idempotencyKey;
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
