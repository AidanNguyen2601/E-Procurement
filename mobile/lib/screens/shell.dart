import '../l10n.dart';
import 'dart:async';

import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart' hide Text;

import '../ui_text.dart';

import '../alerts.dart';
import '../api.dart';
import '../push.dart';
import '../theme.dart';
import '../widgets.dart';
import 'delegation.dart';
import 'devices.dart';
import 'receiving.dart';
import 'stock_request.dart';
import 'stock_issue.dart';
import 'outbox.dart';
import 'stocktake.dart';
import 'settings.dart';
import 'password.dart';
import 'security.dart';
import 'tabs.dart';

/// Khung chính sau khi đăng nhập: thanh dưới, chọn pháp nhân, tài khoản.
class Shell extends StatefulWidget {
  const Shell({super.key, required this.api, required this.onLogout, this.alerts = const NoAlerts()});
  final Alerts alerts;
  final Api api;
  final VoidCallback onLogout;

  @override
  State<Shell> createState() => _ShellState();
}

class _ShellState extends State<Shell> {
  static const _lastTab = 99; // "thẻ cuối" = Thông báo
  Map<String, dynamic>? _me;
  String? _error;
  int _tab = 0;
  int _version = 0; // đổi số này để các thẻ tải lại
  Timer? _timer;
  StreamSubscription<String>? _taps;
  String? _pendingPayload;

  /// Khi ứng dụng đang mở: hỏi thông báo mới mỗi phút.
  static const pollEvery = Duration(seconds: 60);

  @override
  void initState() {
    super.initState();
    widget.api.staleSince.addListener(_onStaleChanged);
    _taps = widget.alerts.taps.listen(_openPayload);
    widget.api.loadOutboxCounts().then((_) => widget.api.flushOutbox());
    _loadProfile().then((_) async {
      final launched = await widget.alerts.launchPayload();
      if (launched != null) _openPayload(launched);
    });
    _startAlerts();
    registerPush(widget.api).then((on) {
      if (on && mounted) _pushes = pushArrivals().listen((_) => _poll());
    });
  }

  @override
  void dispose() {
    _timer?.cancel();
    _pushes?.cancel();
    _taps?.cancel();
    widget.api.staleSince.removeListener(_onStaleChanged);
    super.dispose();
  }

  StreamSubscription<void>? _pushes;

  DateTime? _wasStale;

  /// Có lại mạng (không còn dữ liệu cũ): tải lại thẻ đang xem để khỏi hiểu nhầm là dữ liệu mới.
  void _onStaleChanged() {
    final now = widget.api.staleSince.value;
    if (_wasStale != null && now == null && mounted) {
      setState(() => _version++);
      unawaited(widget.api.flushOutbox());   // có mạng lại: gửi các thao tác làm lúc mất mạng
    }
    _wasStale = now;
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
    unawaited(widget.api.flushOutbox());
    try {
      if (await NotificationPoller(widget.api, widget.alerts).poll() > 0 && mounted) await _loadProfile();
    } catch (_) {
      // lần sau thử lại
    }
  }

  /// Bấm thông báo: "pr:7" mở hồ sơ, "notifications" mở thẻ Thông báo.
  Future<void> _openPayload(String payload) async {
    if (_me == null) {
      _pendingPayload = payload; // hồ sơ người dùng chưa tải xong
      return;
    }
    if (!mounted) return;
    Navigator.of(context).popUntil((r) => r.isFirst);
    final parts = payload.split(':');
    if (parts.length != 2 || int.tryParse(parts[1]) == null) {
      setState(() => _tab = _lastTab);
      return;
    }
    final changed =
        await openDocument(context, widget.api, parts[0], int.parse(parts[1]), _me?['requireSignature'] == true);
    if (changed && mounted) setState(() => _version++);
  }

  Future<void> _push(Widget screen) => Navigator.of(context).push(MaterialPageRoute(builder: (_) => screen));

  Future<void> _loadProfile() async {
    setState(() => _error = null);
    try {
      final me = await widget.api.object('me');
      if (mounted) setState(() => _me = me);
      final pending = _pendingPayload;
      if (pending != null && mounted) {
        _pendingPayload = null;
        unawaited(_openPayload(pending));
      }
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

  void _onAccount(String value, String username) {
    switch (value) {
      case 'password':
        _push(PasswordScreen(api: widget.api, server: widget.api.server, username: username)).then((_) {
          // đổi mật khẩu thành công thì máy chủ đã thu hồi phiên: PasswordScreen đã xóa phiên trên máy
          if (!widget.api.signedIn) widget.onLogout();
        });
      case 'security':
        _push(SecurityScreen(api: widget.api));
      case 'stock-issue':
        _push(StockIssueListScreen(api: widget.api));
      case 'stock-request':
        _push(StockRequestListScreen(api: widget.api, requireSignature: _me?['requireSignature'] == true));
      case 'stocktake':
        _push(StocktakeListScreen(api: widget.api));
      case 'receiving':
        _push(ReceivingListScreen(api: widget.api));
      case 'delegation':
        _push(DelegationScreen(api: widget.api));
      case 'settings':
        _push(SettingsScreen(api: widget.api));
      case 'devices':
        _push(DevicesScreen(
            api: widget.api,
            onSignedOutHere: () {
              Navigator.of(context).popUntil((r) => r.isFirst);
              widget.onLogout();
            }));
      default:
        _logout();
    }
  }

  @override
  Widget build(BuildContext context) {
    final me = _me;
    if (me == null) {
      return Scaffold(
        body: Column(children: [
          SafeArea(bottom: false, child: StaleBanner(api: widget.api)),
          Expanded(
            child: _error == null
                ? const Center(child: CircularProgressIndicator())
                : ErrorState(message: _error!, retry: _loadProfile),
          ),
        ]),
        bottomNavigationBar:
            _error == null ? null : SafeArea(child: TextButton(onPressed: _logout, child: const Text('Đăng xuất'))),
      );
    }

    final requireSignature = me['requireSignature'] == true;
    final unread = me['unread'] as int? ?? 0;
    final entities = (me['entities'] as List).cast<Map<String, dynamic>>();
    final tabs = <(String, IconData, Widget)>[
      ('Trang chủ', Icons.dashboard_outlined, HomeTab(api: widget.api, onReceive: me['canReceive'] == true ? () => _push(ReceivingListScreen(api: widget.api)) : null)),
      if (me['canApprove'] == true)
        ('Chờ duyệt', Icons.task_alt, ApprovalsTab(api: widget.api, requireSignature: requireSignature)),
      ('Đề nghị', Icons.description_outlined, RequestsTab(api: widget.api, requireSignature: requireSignature)),
      (
        'Thông báo',
        Icons.notifications_outlined,
        NotificationsTab(api: widget.api, requireSignature: requireSignature, onRead: _loadProfile)
      ),
    ];
    final index = _tab == _lastTab ? tabs.length - 1 : (_tab < tabs.length ? _tab : 0);
    final wide = MediaQuery.of(context).size.width >= 600;
    Widget destinationIcon((String, IconData, Widget) t) => t.$1 == 'Thông báo' && unread > 0
        ? Badge(label: Text(unread > 99 ? '99+' : '$unread'), child: Icon(t.$2))
        : Icon(t.$2);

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
              tooltip: tr('Chọn pháp nhân'),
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
            tooltip: tr('Tài khoản'),
            icon: const Icon(Icons.more_vert),
            onSelected: (v) => _onAccount(v, me['username'] as String? ?? ''),
            itemBuilder: (_) => [
              const PopupMenuItem(value: 'password', child: Text('Đổi mật khẩu')),
              const PopupMenuItem(value: 'security', child: Text('Xác thực hai lớp')),
              if (me['canReceive'] == true) const PopupMenuItem(value: 'receiving', child: Text('Nhận hàng')),
              if (me['canIssueStock'] == true) const PopupMenuItem(value: 'stock-issue', child: Text('Xuất kho theo phiếu')),
              if (me['canRequestStock'] == true) const PopupMenuItem(value: 'stock-request', child: Text('Yêu cầu cấp phát')),
              if (me['canCount'] == true) const PopupMenuItem(value: 'stocktake', child: Text('Kiểm kê kho')),
              if (me['canApprove'] == true) const PopupMenuItem(value: 'delegation', child: Text('Ủy quyền duyệt')),
              const PopupMenuItem(value: 'settings', child: Text('Cài đặt')),
              const PopupMenuItem(value: 'devices', child: Text('Thiết bị đăng nhập')),
              const PopupMenuItem(value: 'logout', child: Text('Đăng xuất')),
            ],
          ),
        ],
      ),
      body: entities.isEmpty
          ? const Empty('Tài khoản chưa được gán pháp nhân.')
          : Row(children: [
              // máy tính bảng / màn hình ngang: thanh điều hướng dọc bên trái, đỡ tốn chiều cao
              if (wide)
                NavigationRail(
                  key: const Key('rail'),
                  selectedIndex: index,
                  labelType: NavigationRailLabelType.all,
                  onDestinationSelected: (i) => setState(() => _tab = i),
                  destinations: [for (final t in tabs) NavigationRailDestination(icon: destinationIcon(t), label: Text(t.$1))],
                ),
              Expanded(
                child: Column(children: [
                  StaleBanner(api: widget.api, onRetry: () => setState(() => _version++)),
                  OutboxBanner(api: widget.api),
                  Expanded(child: KeyedSubtree(key: ValueKey('${tabs[index].$1}-$_version'), child: tabs[index].$3)),
                ]),
              ),
            ]),
      bottomNavigationBar: wide
          ? null
          : NavigationBar(
              selectedIndex: index,
              onDestinationSelected: (i) => setState(() => _tab = i),
              destinations: [
                for (final t in tabs) NavigationDestination(icon: destinationIcon(t), label: tr(t.$1)),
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
