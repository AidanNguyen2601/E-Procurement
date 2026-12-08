import 'dart:async';

import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../alerts.dart';
import '../api.dart';
import '../theme.dart';
import '../widgets.dart';
import 'password.dart';
import 'tabs.dart';

/// Khung chính sau khi đăng nhập: thanh dưới và chọn pháp nhân.
class Shell extends StatefulWidget {
  const Shell({super.key, required this.api, required this.onLogout, this.alerts = const NoAlerts()});
  final Alerts alerts;
  final Api api;
  final VoidCallback onLogout;

  @override
  State<Shell> createState() => _ShellState();
}

class _ShellState extends State<Shell> {
  Map<String, dynamic>? _me;
  String? _error;
  int _tab = 0;
  int _version = 0; // đổi số này để các thẻ tải lại
  Timer? _timer;

  /// Khi ứng dụng đang mở: hỏi thông báo mới mỗi phút.
  static const pollEvery = Duration(seconds: 60);

  @override
  void initState() {
    super.initState();
    _loadProfile();
    _startAlerts();
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  Future<void> _startAlerts() async {
    _timer = Timer.periodic(pollEvery, (_) => _poll());
    try {
      await widget.alerts.start();
    } catch (_) {
      // máy không cho đặt thông báo: ứng dụng vẫn dùng được
    }
    await _poll();
  }

  Future<void> _poll() async {
    try {
      if (await NotificationPoller(widget.api, widget.alerts).poll() > 0 && mounted) await _loadProfile();
    } catch (_) {
      // lần sau thử lại
    }
  }

  Future<void> _changePassword(String username) async {
    final changed = await Navigator.of(context).push<bool>(MaterialPageRoute(
        builder: (_) => PasswordScreen(api: widget.api, server: widget.api.server, username: username)));
    if (changed == true) widget.onLogout();
  }

  Future<void> _loadProfile() async {
    setState(() => _error = null);
    try {
      final me = await widget.api.object('me');
      if (mounted) setState(() => _me = me);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _logout() async {
    await widget.api.logout();
    widget.onLogout();
  }

  void _switchEntity(String id) {
    setState(() {
      widget.api.entity = id;
      _version++;
    });
    _loadProfile();
  }

  @override
  Widget build(BuildContext context) {
    final me = _me;
    if (me == null) {
      return Scaffold(
        body: Center(
          child: _error == null
              ? const CircularProgressIndicator()
              : Column(mainAxisSize: MainAxisSize.min, children: [
                  Padding(padding: const EdgeInsets.all(24), child: Text(_error!, textAlign: TextAlign.center)),
                  FilledButton(onPressed: _loadProfile, child: const Text('Thử lại')),
                  TextButton(onPressed: _logout, child: const Text('Đăng xuất')),
                ]),
        ),
      );
    }

    final requireSignature = me['requireSignature'] == true;
    final unread = me['unread'] as int? ?? 0;
    final entities = (me['entities'] as List).cast<Map<String, dynamic>>();
    final tabs = <(String, IconData, Widget)>[
      ('Trang chủ', Icons.dashboard_outlined, HomeTab(api: widget.api)),
      if (me['canApprove'] == true)
        ('Chờ duyệt', Icons.task_alt, ApprovalsTab(api: widget.api, requireSignature: requireSignature)),
      ('Đề nghị', Icons.description_outlined, RequestsTab(api: widget.api, requireSignature: requireSignature)),
      (
        'Thông báo',
        Icons.notifications_outlined,
        NotificationsTab(api: widget.api, requireSignature: requireSignature, onRead: _loadProfile)
      ),
    ];
    final index = _tab < tabs.length ? _tab : 0;

    return Scaffold(
      appBar: AppBar(
        toolbarHeight: 76,
        backgroundColor: AppColors.brandDark,
        foregroundColor: Colors.white,
        systemOverlayStyle: SystemUiOverlayStyle.light,
        // Container không có con thì chiếm hết thanh đầu trang
        flexibleSpace: Container(decoration: const BoxDecoration(gradient: AppColors.headerGradient)),
        titleSpacing: 16,
        title: Row(children: [
          CircleAvatar(
            radius: 21,
            backgroundColor: Colors.white.withValues(alpha: 0.18),
            child: Text(_initials(me['fullName'] as String? ?? ''),
                textScaler: TextScaler.noScaling,
                style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700, fontSize: 14)),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(me['fullName'] as String? ?? '',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(color: Colors.white, fontSize: 16, fontWeight: FontWeight.w600)),
              Text('${me['role']} · ${me['department']}',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(color: Color(0xFFC7CAFF), fontSize: 12, fontWeight: FontWeight.w400)),
            ]),
          ),
        ]),
        actions: [
          if (entities.length > 1)
            PopupMenuButton<String>(
              tooltip: 'Chọn pháp nhân',
              icon: const Icon(Icons.business),
              onSelected: _switchEntity,
              itemBuilder: (_) => [
                if (me['allEntitiesAllowed'] == true)
                  CheckedPopupMenuItem(
                      value: 'all', checked: me['entityId'] == null, child: const Text('Toàn tập đoàn')),
                for (final e in entities)
                  CheckedPopupMenuItem(
                      value: '${e['id']}',
                      checked: me['entityId'] == e['id'],
                      child: Text('${e['code']} – ${e['name']}')),
              ],
            ),
          PopupMenuButton<String>(
            key: const Key('account'),
            tooltip: 'Tài khoản',
            icon: const Icon(Icons.more_vert),
            onSelected: (v) => v == 'password' ? _changePassword(me['username'] as String? ?? '') : _logout(),
            itemBuilder: (_) => const [
              PopupMenuItem(value: 'password', child: Text('Đổi mật khẩu')),
              PopupMenuItem(value: 'logout', child: Text('Đăng xuất')),
            ],
          ),
        ],
      ),
      body: entities.isEmpty
          ? const Empty('Tài khoản chưa được gán pháp nhân.')
          : KeyedSubtree(key: ValueKey('${tabs[index].$1}-$_version'), child: tabs[index].$3),
      bottomNavigationBar: NavigationBar(
        selectedIndex: index,
        onDestinationSelected: (i) => setState(() => _tab = i),
        destinations: [
          for (final t in tabs)
            NavigationDestination(
              icon: t.$1 == 'Thông báo' && unread > 0
                  ? Badge(label: Text(unread > 99 ? '99+' : '$unread'), child: Icon(t.$2))
                  : Icon(t.$2),
              label: t.$1,
            ),
        ],
      ),
    );
  }
}

/// Hai chữ cái đầu của họ và tên (vd. "Nguyễn Văn Đức" → "NĐ").
String _initials(String name) {
  final parts = name.trim().split(RegExp(r'\s+')).where((p) => p.isNotEmpty).toList();
  if (parts.isEmpty) return '?';
  final first = parts.first.substring(0, 1);
  return (parts.length == 1 ? first : first + parts.last.substring(0, 1)).toUpperCase();
}
