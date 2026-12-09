import '../l10n.dart';
import 'package:material_ui/material_ui.dart' hide Text;

import '../ui_text.dart';

import '../alerts.dart';
import '../api.dart';
import '../theme.dart';
import '../widgets.dart';

/// Cài đặt trên chính thiết bị này: bảo mật, thông báo, giao diện.
class SettingsScreen extends StatefulWidget {
  const SettingsScreen({super.key, required this.api});
  final Api api;

  @override
  State<SettingsScreen> createState() => _SettingsScreenState();
}

class _SettingsScreenState extends State<SettingsScreen> {
  bool _loading = true;
  bool _bioAvailable = false;
  bool _signing = false;
  String? _error;
  NotificationPrefs _prefs = const NotificationPrefs();

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final available = await widget.api.biometrics.available();
    final signing = await widget.api.hasSigningKey();
    final prefs = await NotificationPrefs.load(widget.api);
    if (mounted) {
      setState(() {
        _bioAvailable = available;
        _signing = signing;
        _prefs = prefs;
        _loading = false;
      });
    }
  }

  Future<void> _setPrefs(NotificationPrefs next) async {
    setState(() => _prefs = next);
    await next.save(widget.api);
  }

  Future<void> _pickTime(bool from) async {
    final current = from ? _prefs.quietFrom! : _prefs.quietTo!;
    final t = await showTimePicker(context: context, initialTime: TimeOfDay(hour: current ~/ 60, minute: current % 60));
    if (t == null) return;
    final m = t.hour * 60 + t.minute;
    await _setPrefs(NotificationPrefs(muted: _prefs.muted, quietFrom: from ? m : _prefs.quietFrom, quietTo: from ? _prefs.quietTo : m));
  }

  Future<String?> _askPassword() => showDialog<String>(
        context: context,
        builder: (_) => const _PasswordDialog(),
      );

  Future<void> _toggleSigning(bool on) async {
    setState(() => _error = null);
    try {
      if (on) {
        if (!await widget.api.biometrics.confirm('Xác nhận để bật ký bằng vân tay')) return;
        final password = await _askPassword();
        if (password == null || password.isEmpty) return;
        await widget.api.enableBiometricSigning(password);
      } else {
        await widget.api.disableBiometricSigning();
      }
      if (mounted) setState(() => _signing = on);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _toggleLock(bool on) async {
    setState(() => _error = null);
    // bật hay tắt đều phải xác nhận: người nhặt được máy đang mở không tắt được khóa
    if (!await widget.api.biometrics.confirm(on ? 'Xác nhận để bật khóa ứng dụng' : 'Xác nhận để tắt khóa ứng dụng')) return;
    await widget.api.setLock(on);
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Cài đặt')),
      body: _loading
          ? const Center(child: CircularProgressIndicator())
          : ListView(padding: const EdgeInsets.all(16), children: [
              const SectionTitle('Bảo mật thiết bị'),
              Card(
                child: Column(children: [
                  SwitchListTile(
                    key: const Key('signingSwitch'),
                    secondary: const Icon(Icons.fingerprint),
                    title: const Text('Ký duyệt bằng vân tay / khuôn mặt'),
                    subtitle: const Text('Nhập mật khẩu một lần để bật; về sau chỉ cần xác nhận trên máy. Mật khẩu không được lưu trên máy.'),
                    value: _signing,
                    onChanged: _bioAvailable ? _toggleSigning : null,
                  ),
                  const Divider(height: 1),
                  ValueListenableBuilder<bool>(
                    valueListenable: widget.api.lockEnabled,
                    builder: (_, locked, __) => SwitchListTile(
                      key: const Key('lockSwitch'),
                      secondary: const Icon(Icons.lock_outline),
                      title: const Text('Khóa ứng dụng'),
                      subtitle: const Text('Yêu cầu xác nhận khi mở lại ứng dụng sau khi rời đi hơn 30 giây.'),
                      value: locked,
                      onChanged: _bioAvailable ? _toggleLock : null,
                    ),
                  ),
                ]),
              ),
              if (!_bioAvailable)
                Padding(
                  padding: const EdgeInsets.fromLTRB(4, 8, 4, 0),
                  child: Text('Máy chưa đặt khóa màn hình / vân tay nên chưa dùng được hai mục trên. Đặt trong Cài đặt của máy rồi quay lại.',
                      style: TextStyle(color: AppColors.muted, fontSize: 13)),
                ),
              Padding(
                padding: const EdgeInsets.fromLTRB(4, 8, 4, 0),
                child: Text('Bản phát hành chặn chụp màn hình và ẩn nội dung khi xem danh sách ứng dụng gần đây.',
                    style: TextStyle(color: AppColors.muted, fontSize: 13)),
              ),
              const SectionTitle('Ngôn ngữ'),
              Card(
                child: ValueListenableBuilder<String>(
                  valueListenable: widget.api.language,
                  builder: (_, code, __) => Padding(
                    padding: const EdgeInsets.all(12),
                    child: SegmentedButton<String>(
                      key: const Key('languageMode'),
                      showSelectedIcon: false,
                      segments: const [
                        ButtonSegment(value: 'vi', label: Text('Tiếng Việt')),
                        ButtonSegment(value: 'en', label: Text('English')),
                      ],
                      selected: {code},
                      onSelectionChanged: (s) => widget.api.setLanguage(s.first),
                    ),
                  ),
                ),
              ),
              const SectionTitle('Giao diện'),
              Card(
                child: ValueListenableBuilder<String>(
                  valueListenable: widget.api.themeMode,
                  builder: (_, mode, __) => Padding(
                    padding: const EdgeInsets.all(12),
                    child: SegmentedButton<String>(
                      key: const Key('themeMode'),
                      showSelectedIcon: false,
                      segments: const [
                        ButtonSegment(value: 'system', label: Text('Theo máy'), icon: Icon(Icons.phone_android)),
                        ButtonSegment(value: 'light', label: Text('Sáng'), icon: Icon(Icons.light_mode_outlined)),
                        ButtonSegment(value: 'dark', label: Text('Tối'), icon: Icon(Icons.dark_mode_outlined)),
                      ],
                      selected: {mode},
                      onSelectionChanged: (s) => widget.api.setTheme(s.first),
                    ),
                  ),
                ),
              ),
              const SectionTitle('Thông báo trên máy'),
              Card(
                child: Column(children: [
                  for (final g in [...kindGroups.keys, otherGroup])
                    SwitchListTile(
                      key: Key('notify-$g'),
                      title: Text(g),
                      value: !_prefs.muted.contains(g),
                      onChanged: (on) => _setPrefs(NotificationPrefs(
                          muted: {..._prefs.muted}..remove(g)..addAll(on ? const {} : {g}),
                          quietFrom: _prefs.quietFrom,
                          quietTo: _prefs.quietTo)),
                    ),
                  const Divider(height: 1),
                  SwitchListTile(
                    key: const Key('quietSwitch'),
                    title: const Text('Giờ yên lặng'),
                    subtitle: Text(_prefs.hasQuiet ? 'Không báo từ ${_hm(_prefs.quietFrom!)} đến ${_hm(_prefs.quietTo!)}' : 'Tắt'),
                    value: _prefs.hasQuiet,
                    onChanged: (on) => _setPrefs(NotificationPrefs(
                        muted: _prefs.muted, quietFrom: on ? 22 * 60 : null, quietTo: on ? 6 * 60 : null)),
                  ),
                  if (_prefs.hasQuiet)
                    Padding(
                      padding: const EdgeInsets.fromLTRB(16, 0, 16, 12),
                      child: Row(children: [
                        Expanded(
                            child: OutlinedButton(
                                key: const Key('quietFrom'),
                                onPressed: () => _pickTime(true),
                                child: Text('Từ ${_hm(_prefs.quietFrom!)}'))),
                        const SizedBox(width: 8),
                        Expanded(
                            child: OutlinedButton(
                                key: const Key('quietTo'),
                                onPressed: () => _pickTime(false),
                                child: Text('Đến ${_hm(_prefs.quietTo!)}'))),
                      ]),
                    ),
                ]),
              ),
              Padding(
                padding: const EdgeInsets.fromLTRB(4, 8, 4, 0),
                child: Text('Chỉ ẩn thông báo hiện trên màn hình máy; danh sách Thông báo trong ứng dụng vẫn đầy đủ.',
                    style: TextStyle(color: AppColors.muted, fontSize: 13)),
              ),
              if (_error != null)
                Padding(
                  padding: const EdgeInsets.only(top: 12),
                  child: Text(_error!, style: const TextStyle(color: AppColors.danger)),
                ),
            ]),
    );
  }
}

class _PasswordDialog extends StatefulWidget {
  const _PasswordDialog();
  @override
  State<_PasswordDialog> createState() => _PasswordDialogState();
}

class _PasswordDialogState extends State<_PasswordDialog> {
  final _c = TextEditingController();

  @override
  void dispose() {
    _c.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AlertDialog(
        title: const Text('Nhập mật khẩu'),
        content: TextField(
            key: const Key('enrollPassword'),
            controller: _c,
            obscureText: true,
            autofocus: true,
            decoration: InputDecoration(labelText: tr('Mật khẩu hiện tại'))),
        actions: [
          TextButton(onPressed: () => Navigator.of(context).pop(), child: const Text('Hủy')),
          FilledButton(key: const Key('enrollOk'), onPressed: () => Navigator.of(context).pop(_c.text), child: const Text('Xác nhận')),
        ],
      );
}

String _hm(int minutes) => '${(minutes ~/ 60).toString().padLeft(2, '0')}:${(minutes % 60).toString().padLeft(2, '0')}';
