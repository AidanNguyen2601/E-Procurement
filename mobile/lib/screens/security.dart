import '../l10n.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart' hide Text;

import '../ui_text.dart';

import '../api.dart';
import '../theme.dart';
import '../widgets.dart';

/// Bật / tắt xác thực hai lớp (TOTP) ngay trong ứng dụng.
class SecurityScreen extends StatefulWidget {
  const SecurityScreen({super.key, required this.api});
  final Api api;

  @override
  State<SecurityScreen> createState() => _SecurityScreenState();
}

class _SecurityScreenState extends State<SecurityScreen> {
  Map<String, dynamic>? _status;
  Map<String, dynamic>? _setup; // khóa đang cài đặt
  List<String>? _recovery; // mã khôi phục vừa tạo
  String? _error;
  bool _busy = false;
  final _code = TextEditingController();
  final _password = TextEditingController();

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _code.dispose();
    _password.dispose();
    super.dispose();
  }

  Future<void> _run(Future<void> Function() action) async {
    if (_busy) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await action();
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _load() => _run(() async {
        final status = await widget.api.twoFactorStatus();
        if (mounted) setState(() => _status = status);
      });

  Future<void> _copy(String text, String what) async {
    await Clipboard.setData(ClipboardData(text: text));
    if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text('Đã sao chép $what.')));
  }

  @override
  Widget build(BuildContext context) {
    final status = _status;
    return Scaffold(
      appBar: AppBar(title: const Text('Xác thực hai lớp')),
      body: status == null
          ? (_error == null
              ? const Center(child: CircularProgressIndicator())
              : ErrorState(message: _error!, retry: _load))
          : ListView(padding: const EdgeInsets.all(16), children: [_content(status)]),
    );
  }

  Widget _content(Map<String, dynamic> status) {
    if (_recovery != null) return _recoveryCard();
    if (_setup != null) return _setupCard();
    final enabled = status['enabled'] == true, required = status['required'] == true;
    return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
      Card(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Row(children: [
            IconBubble(enabled ? Icons.verified_user_outlined : Icons.shield_outlined,
                color: enabled ? AppColors.success : AppColors.warning),
            const SizedBox(width: 12),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(enabled ? 'Đang bật' : 'Chưa bật',
                    style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 16)),
                Text(
                  enabled
                      ? 'Còn ${status['recoveryLeft']} mã khôi phục.'
                      : required
                          ? 'Vai trò của bạn bắt buộc bật xác thực hai lớp.'
                          : 'Thêm một mã 6 số từ ứng dụng xác thực mỗi lần đăng nhập.',
                  style: TextStyle(color: AppColors.muted, fontSize: 13),
                ),
              ]),
            ),
          ]),
        ),
      ),
      if (_error != null)
        Padding(
            padding: const EdgeInsets.only(bottom: 10),
            child: Text(_error!, style: const TextStyle(color: AppColors.danger))),
      if (!enabled)
        FilledButton(
          key: const Key('start2fa'),
          onPressed: _busy
              ? null
              : () => _run(() async {
                    final setup = await widget.api.startTwoFactor();
                    if (mounted) setState(() => _setup = setup);
                  }),
          child: const Text('Bật xác thực hai lớp'),
        )
      else if (required)
        Text('Không thể tắt vì vai trò của bạn bắt buộc xác thực hai lớp.',
            style: TextStyle(color: AppColors.muted))
      else ...[
        const SectionTitle('Tắt xác thực hai lớp'),
        TextField(
            key: const Key('disablePassword'),
            controller: _password,
            obscureText: true,
            decoration: InputDecoration(labelText: tr('Mật khẩu'), prefixIcon: const Icon(Icons.lock_outline))),
        const SizedBox(height: 10),
        TextField(
            key: const Key('disableCode'),
            controller: _code,
            keyboardType: TextInputType.number,
            decoration:
                InputDecoration(labelText: tr('Mã 6 số hoặc mã khôi phục'), prefixIcon: const Icon(Icons.shield_outlined))),
        const SizedBox(height: 12),
        OutlinedButton(
          key: const Key('disable2fa'),
          style: OutlinedButton.styleFrom(foregroundColor: AppColors.danger),
          onPressed: _busy
              ? null
              : () => _run(() async {
                    await widget.api.disableTwoFactor(_password.text, _code.text.trim());
                    _password.clear();
                    _code.clear();
                    final status = await widget.api.twoFactorStatus();
                    if (mounted) setState(() => _status = status);
                  }),
          child: const Text('Tắt'),
        ),
      ],
    ]);
  }

  Widget _setupCard() {
    final secret = _setup!['secret'] as String;
    final spaced = RegExp('.{1,4}').allMatches(secret).map((m) => m.group(0)).join(' ');
    return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
      const Text(
          '1. Mở ứng dụng xác thực (Google Authenticator, Microsoft Authenticator, Authy…) và thêm tài khoản bằng khóa này:'),
      const SizedBox(height: 10),
      Card(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(children: [
            SelectableText(spaced,
                textAlign: TextAlign.center,
                style: const TextStyle(fontSize: 19, fontWeight: FontWeight.w700, letterSpacing: 1.5)),
            const SizedBox(height: 6),
            Text('Tài khoản: ${_setup!['account']} · Loại: theo thời gian',
                style: TextStyle(fontSize: 12, color: AppColors.muted)),
            TextButton.icon(
                key: const Key('copySecret'),
                onPressed: () => _copy(secret, 'khóa'),
                icon: const Icon(Icons.copy, size: 18),
                label: const Text('Sao chép khóa')),
          ]),
        ),
      ),
      const SizedBox(height: 10),
      const Text('2. Nhập mã 6 số đang hiển thị trong ứng dụng xác thực:'),
      const SizedBox(height: 10),
      TextField(
          key: const Key('code2fa'),
          controller: _code,
          keyboardType: TextInputType.number,
          maxLength: 6,
          decoration: InputDecoration(labelText: tr('Mã 6 số'), prefixIcon: const Icon(Icons.pin_outlined))),
      if (_error != null)
        Padding(
            padding: const EdgeInsets.only(bottom: 8),
            child: Text(_error!, style: const TextStyle(color: AppColors.danger))),
      FilledButton(
        key: const Key('confirm2fa'),
        onPressed: _busy
            ? null
            : () => _run(() async {
                  final codes = await widget.api.confirmTwoFactor(_code.text.trim());
                  _code.clear();
                  if (mounted) setState(() => _recovery = codes);
                }),
        child: const Text('Xác nhận và bật'),
      ),
    ]);
  }

  Widget _recoveryCard() => Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        const Row(children: [
          IconBubble(Icons.verified_user_outlined, color: AppColors.success),
          SizedBox(width: 12),
          Expanded(child: Text('Đã bật xác thực hai lớp', style: TextStyle(fontWeight: FontWeight.w700, fontSize: 17))),
        ]),
        const SizedBox(height: 14),
        Container(
          padding: const EdgeInsets.all(14),
          decoration:
              BoxDecoration(color: AppColors.warning.withValues(alpha: 0.1), borderRadius: BorderRadius.circular(14)),
          child: const Text(
              'Lưu các mã khôi phục dưới đây ở nơi an toàn. Mỗi mã dùng được một lần khi mất điện thoại, và sẽ không hiện lại.'),
        ),
        const SizedBox(height: 10),
        Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Wrap(spacing: 18, runSpacing: 8, children: [
              for (final c in _recovery!)
                SelectableText(c,
                    style: const TextStyle(fontFamily: 'monospace', fontSize: 15, fontWeight: FontWeight.w600)),
            ]),
          ),
        ),
        TextButton.icon(
            key: const Key('copyRecovery'),
            onPressed: () => _copy(_recovery!.join('\n'), 'mã khôi phục'),
            icon: const Icon(Icons.copy, size: 18),
            label: const Text('Sao chép tất cả')),
        const SizedBox(height: 6),
        FilledButton(
            key: const Key('recoverySaved'),
            onPressed: () => Navigator.of(context).pop(),
            child: const Text('Tôi đã lưu')),
      ]);
}
