import 'dart:async';
import 'dart:ui';

import 'package:flutter/foundation.dart';
import 'package:material_ui/material_ui.dart' hide Text;

import 'ui_text.dart';

import 'alerts.dart';
import 'api.dart';
import 'app_lock.dart';
import 'device_security.dart';
import 'l10n.dart';
import 'screens/login.dart';
import 'screens/shell.dart';
import 'screens/update.dart';
import 'theme.dart';
import 'version.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  final api = Api(store: const SecureSessionStore(), biometrics: DeviceBiometrics());
  // lỗi không lường trước được gửi về máy chủ của tổ chức để quản trị xem (Quản trị → Lỗi ứng dụng điện thoại)
  FlutterError.onError = (details) {
    FlutterError.presentError(details);
    unawaited(api.reportError(details.exception, details.stack));
  };
  PlatformDispatcher.instance.onError = (error, stack) {
    unawaited(api.reportError(error, stack));
    return true;
  };
  runApp(EProcApp(api: api, alerts: DeviceAlerts()));
}

class EProcApp extends StatefulWidget {
  const EProcApp({super.key, required this.api, this.alerts = const NoAlerts()});
  final Alerts alerts;
  final Api api;

  @override
  State<EProcApp> createState() => _EProcAppState();
}

class _EProcAppState extends State<EProcApp> {
  final _navigator = GlobalKey<NavigatorState>();
  bool _ready = false;
  String? _notice;
  VersionStatus? _version;
  bool _updateHidden = false;

  @override
  void initState() {
    super.initState();
    widget.api.onSignedOut = (message) {
      widget.alerts.stop().ignore();
      _navigator.currentState?.popUntil((route) => route.isFirst);
      setState(() => _notice = message);
    };
    _restore();
  }

  Future<void> _restore() async {
    try {
      await widget.api.restore();
    } catch (_) {
      // kho lưu trên máy hỏng thì đăng nhập lại
    }
    if (mounted) setState(() => _ready = true);
    await _checkVersion();
  }

  Future<void> _checkVersion() async {
    final status = await widget.api.checkVersion();
    if (mounted) setState(() => _version = status);
  }

  @override
  Widget build(BuildContext context) {
    final version = _version;
    return ListenableBuilder(
      listenable: Listenable.merge([widget.api.themeMode, widget.api.language]),
      builder: (context, _) => _app(context, version, widget.api.themeMode.value),
    );
  }

  Widget _app(BuildContext context, VersionStatus? version, String mode) {
    return MaterialApp(
      title: 'eProcurement',
      navigatorKey: _navigator,
      debugShowCheckedModeBanner: false,
      // lịch, nút Hủy / OK… của hệ thống cũng bằng tiếng Việt
      locale: Locale(widget.api.language.value),
      supportedLocales: const [Locale('vi'), Locale('en')],
      localizationsDelegates: GlobalMaterialLocalizations.delegates,
      theme: buildTheme(),
      darkTheme: buildTheme(dark: true),
      themeMode: switch (mode) { 'dark' => ThemeMode.dark, 'light' => ThemeMode.light, _ => ThemeMode.system },
      // màu của ứng dụng đọc cờ AppColors.dark; đổi giao diện thì dựng lại cả cây (khóa theo giao diện)
      builder: (context, child) {
        final dark = Theme.of(context).brightness == Brightness.dark;
        AppColors.dark = dark;
        return KeyedSubtree(key: ValueKey('$dark-${Lang.en}'), child: _frame(version, child));
      },
      home: !_ready
          ? const Scaffold(body: Center(child: CircularProgressIndicator()))
          : version != null && version.mustUpdate
              ? UpdateRequiredScreen(status: version, onRetry: _checkVersion)
              : widget.api.signedIn
                  ? AppLock(
                      api: widget.api,
                      onSignOut: () async {
                        await widget.api.logout();
                        widget.alerts.stop().ignore();
                        if (mounted) setState(() => _notice = null);
                      },
                      child: Shell(
                          api: widget.api,
                          alerts: widget.alerts,
                          onLogout: () {
                            widget.alerts.stop().ignore();
                            setState(() => _notice = null);
                          }))
                  : LoginScreen(api: widget.api, notice: _notice, onSignedIn: () => setState(() => _notice = null)),
    );
  }

  /// Có bản mới (chưa bắt buộc): một dòng nhắc phía trên, ẩn được.
  Widget _frame(VersionStatus? version, Widget? child) => Column(children: [
        if (version != null && !version.mustUpdate && version.canUpdate && !_updateHidden && widget.api.signedIn)
          Material(
            color: AppColors.brandSoft,
            child: SafeArea(
              bottom: false,
              child: Padding(
                padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
                child: Row(children: [
                  const Icon(Icons.system_update, size: 18, color: AppColors.brand),
                  const SizedBox(width: 8),
                  Expanded(
                      child: Text(
                          'Có bản ${version.latest} mới hơn (bạn đang dùng $appVersion).${version.url == null ? '' : ' ${version.url}'}',
                          style: const TextStyle(fontSize: 12.5))),
                  IconButton(
                      key: const Key('hideUpdate'),
                      visualDensity: VisualDensity.compact,
                      onPressed: () => setState(() => _updateHidden = true),
                      icon: const Icon(Icons.close, size: 18)),
                ]),
              ),
            ),
          ),
        // máy tính bảng: nội dung không giãn quá rộng
        Expanded(
            child: Center(
                child: ConstrainedBox(constraints: const BoxConstraints(maxWidth: 1000), child: child ?? const SizedBox.shrink()))),
      ]);
}
