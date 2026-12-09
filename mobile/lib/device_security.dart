import 'package:flutter/foundation.dart';
import 'package:local_auth/local_auth.dart';
import 'package:local_auth_android/local_auth_android.dart';

/// Xác nhận người cầm máy bằng vân tay / khuôn mặt (hoặc mã khóa màn hình của máy).
abstract class Biometrics {
  /// Máy có thiết lập khóa màn hình / sinh trắc học để dùng không.
  Future<bool> available();

  /// Hiện hộp thoại xác nhận; true nếu đúng người.
  Future<bool> confirm(String reason);
}

/// Không có (kiểm thử, nền tảng không hỗ trợ).
class NoBiometrics implements Biometrics {
  const NoBiometrics();
  @override
  Future<bool> available() async => false;
  @override
  Future<bool> confirm(String reason) async => false;
}

class DeviceBiometrics implements Biometrics {
  final _auth = LocalAuthentication();
  bool get _supported => defaultTargetPlatform == TargetPlatform.android || defaultTargetPlatform == TargetPlatform.iOS;

  @override
  Future<bool> available() async {
    if (!_supported) return false;
    try {
      return await _auth.isDeviceSupported();
    } catch (_) {
      return false;
    }
  }

  @override
  Future<bool> confirm(String reason) async {
    if (!_supported) return false;
    try {
      return await _auth.authenticate(
        localizedReason: reason,
        authMessages: const [
          AndroidAuthMessages(
              signInTitle: 'Xác thực', biometricHint: '', cancelButton: 'Hủy', biometricRequiredTitle: 'Cần vân tay hoặc khuôn mặt'),
        ],
        options: const AuthenticationOptions(stickyAuth: true),
      );
    } catch (_) {
      return false;
    }
  }
}
