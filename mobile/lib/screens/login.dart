import 'package:material_ui/material_ui.dart';

import '../api.dart';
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
    return Scaffold(
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              Text('eProcurement', textAlign: TextAlign.center, style: Theme.of(context).textTheme.headlineMedium),
              const SizedBox(height: 24),
              if (message != null)
                Padding(
                  padding: const EdgeInsets.only(bottom: 12),
                  child: Text(message, style: TextStyle(color: Theme.of(context).colorScheme.error)),
                ),
              TextField(
                key: const Key('username'),
                controller: _username,
                autocorrect: false,
                textInputAction: TextInputAction.next,
                decoration: const InputDecoration(labelText: 'Tên đăng nhập', border: OutlineInputBorder()),
              ),
              const SizedBox(height: 12),
              TextField(
                key: const Key('password'),
                controller: _password,
                obscureText: true,
                onSubmitted: (_) => _submit(),
                decoration: const InputDecoration(labelText: 'Mật khẩu', border: OutlineInputBorder()),
              ),
              if (_needCode) ...[
                const SizedBox(height: 12),
                TextField(
                  key: const Key('code'),
                  controller: _code,
                  keyboardType: TextInputType.number,
                  onSubmitted: (_) => _submit(),
                  decoration: const InputDecoration(labelText: 'Mã xác thực hai lớp', border: OutlineInputBorder()),
                ),
              ],
              const SizedBox(height: 16),
              FilledButton(
                key: const Key('signIn'),
                onPressed: _busy ? null : _submit,
                child: Text(_busy ? 'Đang đăng nhập…' : 'Đăng nhập'),
              ),
              const SizedBox(height: 24),
              TextField(
                controller: _server,
                keyboardType: TextInputType.url,
                autocorrect: false,
                decoration: const InputDecoration(labelText: 'Địa chỉ máy chủ', isDense: true),
              ),
            ]),
          ),
        ),
      ),
    );
  }
}
