import 'package:material_ui/material_ui.dart';

import 'alerts.dart';
import 'api.dart';
import 'screens/login.dart';
import 'screens/shell.dart';

void main() => runApp(EProcApp(api: Api(store: const SecureSessionStore()), alerts: DeviceAlerts()));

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
  }

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'eProcurement',
      navigatorKey: _navigator,
      debugShowCheckedModeBanner: false,
      // lịch, nút Hủy / OK… của hệ thống cũng bằng tiếng Việt
      locale: const Locale('vi'),
      supportedLocales: const [Locale('vi')],
      localizationsDelegates: GlobalMaterialLocalizations.delegates,
      theme: ThemeData(colorSchemeSeed: const Color(0xFF4F46E5)),
      home: !_ready
          ? const Scaffold(body: Center(child: CircularProgressIndicator()))
          : widget.api.signedIn
              ? Shell(
                  api: widget.api,
                  alerts: widget.alerts,
                  onLogout: () {
                    widget.alerts.stop().ignore();
                    setState(() => _notice = null);
                  })
              : LoginScreen(api: widget.api, notice: _notice, onSignedIn: () => setState(() => _notice = null)),
    );
  }
}
