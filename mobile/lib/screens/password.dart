import 'package:material_ui/material_ui.dart';

import '../api.dart';

/// Đổi mật khẩu, dùng cả khi bị buộc đổi lúc đăng nhập. Đóng với true khi đã đổi.
class PasswordScreen extends StatefulWidget {
  const PasswordScreen(
      {super.key, required this.api, required this.server, required this.username, this.current = '', this.notice});
  final Api api;
  final String server;
  final String username;
  final String current;
  final String? notice;

  @override
  State<PasswordScreen> createState() => _PasswordScreenState();
}

class _PasswordScreenState extends State<PasswordScreen> {
  late final _current = TextEditingController(text: widget.current);
  final _new = TextEditingController();
  final _again = TextEditingController();
  final _code = TextEditingController();
  bool _needCode = false;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _current.dispose();
    _new.dispose();
    _again.dispose();
    _code.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_busy) return;
    if (_new.text.isEmpty || _new.text != _again.text) {
      setState(() => _error = 'Hai lần nhập mật khẩu mới chưa khớp.');
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await widget.api.changePassword(widget.server, widget.username, _current.text, _new.text,
          code: _needCode ? _code.text : null);
      if (mounted) Navigator.of(context).pop(true);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _error = e.message;
        _needCode = _needCode || e.needCode;
        _busy = false;
      });
    }
  }

  Widget _field(Key key, TextEditingController c, String label) => Padding(
        padding: const EdgeInsets.only(bottom: 12),
        child: TextField(
            key: key,
            controller: c,
            obscureText: true,
            decoration: InputDecoration(labelText: label, border: const OutlineInputBorder())),
      );

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Đổi mật khẩu')),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        if (widget.notice != null) Padding(padding: const EdgeInsets.only(bottom: 12), child: Text(widget.notice!)),
        _field(const Key('currentPassword'), _current, 'Mật khẩu hiện tại'),
        _field(const Key('newPassword'), _new, 'Mật khẩu mới'),
        _field(const Key('repeatPassword'), _again, 'Nhập lại mật khẩu mới'),
        if (_needCode)
          TextField(
              key: const Key('code'),
              controller: _code,
              keyboardType: TextInputType.number,
              decoration: const InputDecoration(labelText: 'Mã xác thực hai lớp', border: OutlineInputBorder())),
        if (_error != null)
          Padding(
              padding: const EdgeInsets.symmetric(vertical: 8),
              child: Text(_error!, style: TextStyle(color: Theme.of(context).colorScheme.error))),
        FilledButton(
            key: const Key('changePassword'),
            onPressed: _busy ? null : _submit,
            child: Text(_busy ? 'Đang gửi…' : 'Đổi mật khẩu')),
      ]),
    );
  }
}
