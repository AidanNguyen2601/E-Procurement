import '../l10n.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart' hide Text;

import '../ui_text.dart';

import '../api.dart';
import '../theme.dart';
import 'password.dart';

class LoginScreen extends StatefulWidget {
  const LoginScreen({super.key, required this.api, required this.onSignedIn, this.notice});
  final Api api;
  final VoidCallback onSignedIn;
  final String? notice;

  @override
  State<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends State<LoginScreen> {
  late final _server = TextEditingController(text: widget.api.server);
  final _username = TextEditingController();
  final _password = TextEditingController();
  final _code = TextEditingController();
  bool _needCode = false;
  bool _showPassword = false;
  bool _showServer = false;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _server.dispose();
    _username.dispose();
    _password.dispose();
    _code.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_busy) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await widget.api.login(_server.text, _username.text, _password.text, code: _needCode ? _code.text : null);
      widget.onSignedIn();
    } on ApiException catch (e) {
      if (!mounted) return;
      if (e.mustChange) {
        await _forceChange(e.message);
        return;
      }
      if (!mounted) return;
      setState(() {
        _error = e.message;
        _needCode = _needCode || e.needCode;
        _busy = false;
      });
    }
  }

  Future<void> _forceChange(String reason) async {
    final changed = await Navigator.of(context).push<bool>(MaterialPageRoute(
        builder: (_) => PasswordScreen(
            api: widget.api, server: _server.text, username: _username.text, current: _password.text, notice: reason)));
    if (!mounted) return;
    setState(() {
      _busy = false;
      if (changed == true) {
        _password.clear();
        _code.clear();
        _needCode = false;
        _error = 'Đã đổi mật khẩu – đăng nhập bằng mật khẩu mới.';
      }
    });
  }

  @override
  Widget build(BuildContext context) {
    final message = _error ?? widget.notice;
    // nền tối: giờ / pin trên thanh trạng thái phải màu sáng
    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: SystemUiOverlayStyle.light,
      child: Scaffold(
        backgroundColor: AppColors.brandDark,
        body: Container(
          decoration: const BoxDecoration(gradient: AppColors.headerGradient),
          child: SafeArea(
            child: Center(
              child: SingleChildScrollView(
                padding: const EdgeInsets.all(24),
                child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  Center(
                    child: Container(
                      width: 72,
                      height: 72,
                      decoration: BoxDecoration(
                          color: Colors.white.withValues(alpha: 0.14), borderRadius: BorderRadius.circular(22)),
                      child: const Icon(Icons.shopping_cart_outlined, color: Colors.white, size: 38),
                    ),
                  ),
                  const SizedBox(height: 16),
                  const Text('eProcurement',
                      textAlign: TextAlign.center,
                      style: TextStyle(color: Colors.white, fontSize: 28, fontWeight: FontWeight.w700)),
                  const Text('Mua sắm và phê duyệt mọi lúc',
                      textAlign: TextAlign.center, style: TextStyle(color: Color(0xFFC7CAFF), fontSize: 13.5)),
                  const SizedBox(height: 28),
                  Card(
                    margin: EdgeInsets.zero,
                    child: Padding(
                      padding: const EdgeInsets.all(20),
                      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                        if (message != null)
                          Padding(
                            padding: const EdgeInsets.only(bottom: 12),
                            child: Text(message, style: const TextStyle(color: AppColors.danger)),
                          ),
                        TextField(
                          key: const Key('username'),
                          controller: _username,
                          autocorrect: false,
                          textInputAction: TextInputAction.next,
                          decoration:
                              InputDecoration(labelText: tr('Tên đăng nhập'), prefixIcon: const Icon(Icons.person_outline)),
                        ),
                        const SizedBox(height: 12),
                        TextField(
                          key: const Key('password'),
                          controller: _password,
                          obscureText: !_showPassword,
                          onSubmitted: (_) => _submit(),
                          decoration: InputDecoration(
                            labelText: tr('Mật khẩu'),
                            prefixIcon: const Icon(Icons.lock_outline),
                            suffixIcon: IconButton(
                              tooltip: _showPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu',
                              onPressed: () => setState(() => _showPassword = !_showPassword),
                              icon: Icon(_showPassword ? Icons.visibility_off_outlined : Icons.visibility_outlined),
                            ),
                          ),
                        ),
                        if (_needCode) ...[
                          const SizedBox(height: 12),
                          TextField(
                            key: const Key('code'),
                            controller: _code,
                            keyboardType: TextInputType.number,
                            onSubmitted: (_) => _submit(),
                            decoration: InputDecoration(
                                labelText: tr('Mã xác thực hai lớp'), prefixIcon: const Icon(Icons.shield_outlined)),
                          ),
                        ],
                        const SizedBox(height: 18),
                        FilledButton(
                          key: const Key('signIn'),
                          onPressed: _busy ? null : _submit,
                          child: Text(_busy ? 'Đang đăng nhập…' : 'Đăng nhập'),
                        ),
                        if (_showServer) ...[
                          const SizedBox(height: 14),
                          TextField(
                            controller: _server,
                            keyboardType: TextInputType.url,
                            autocorrect: false,
                            decoration: InputDecoration(
                                labelText: tr('Địa chỉ máy chủ'), prefixIcon: const Icon(Icons.dns_outlined)),
                          ),
                        ],
                      ]),
                    ),
                  ),
                  const SizedBox(height: 12),
                  TextButton.icon(
                    onPressed: () => setState(() => _showServer = !_showServer),
                    style: TextButton.styleFrom(foregroundColor: const Color(0xFFC7CAFF)),
                    icon: const Icon(Icons.settings_outlined, size: 18),
                    label: Text(_showServer ? 'Ẩn cài đặt máy chủ' : 'Cài đặt máy chủ'),
                  ),
                ]),
              ),
            ),
          ),
        ),
      ),
    );
  }
}
