import 'package:material_ui/material_ui.dart' hide Text;

import 'ui_text.dart';

import 'api.dart';
import 'theme.dart';
import 'widgets.dart';

/// Khóa ứng dụng: khi bật, mở ứng dụng hoặc quay lại sau [grace] phải xác nhận vân tay / khuôn mặt / mã khóa máy.
/// Che toàn bộ nội dung bằng một màn hình khóa nên không ai xem được chứng từ trên máy đang mở sẵn.
class AppLock extends StatefulWidget {
  const AppLock({super.key, required this.api, required this.child, this.grace = const Duration(seconds: 30), this.onSignOut});
  final Api api;
  final Widget child;

  /// Rời ứng dụng ngắn hơn khoảng này thì không khóa (vd. kéo thanh thông báo, đổi ứng dụng một lát).
  final Duration grace;
  final VoidCallback? onSignOut;

  @override
  State<AppLock> createState() => _AppLockState();
}

class _AppLockState extends State<AppLock> with WidgetsBindingObserver {
  bool _locked = false;
  bool _asking = false;
  String? _message;
  DateTime? _left;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    widget.api.lockEnabled.addListener(_changed);
    if (widget.api.lockEnabled.value) {
      _locked = true; // mở ứng dụng từ đầu: hỏi ngay
      WidgetsBinding.instance.addPostFrameCallback((_) => _unlock());
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    widget.api.lockEnabled.removeListener(_changed);
    super.dispose();
  }

  void _changed() {
    if (!widget.api.lockEnabled.value && _locked) setState(() => _locked = false);
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (!widget.api.lockEnabled.value) return;
    if (state == AppLifecycleState.paused || state == AppLifecycleState.hidden) {
      _left ??= DateTime.now();
    } else if (state == AppLifecycleState.resumed) {
      final left = _left;
      _left = null;
      if (left != null && DateTime.now().difference(left) >= widget.grace && !_locked) {
        setState(() {
          _locked = true;
          _message = null;
        });
        _unlock();
      }
    }
  }

  Future<void> _unlock() async {
    if (_asking) return;
    _asking = true;
    final ok = await widget.api.biometrics.confirm('Mở khóa eProcurement');
    _asking = false;
    if (!mounted) return;
    setState(() {
      if (ok) {
        _locked = false;
        _message = null;
      } else {
        _message = 'Chưa xác nhận được. Thử lại hoặc đăng xuất.';
      }
    });
  }

  @override
  Widget build(BuildContext context) {
    return Stack(children: [
      widget.child,
      if (_locked)
        Positioned.fill(
          child: Material(
            key: const Key('lockScreen'),
            color: AppColors.surface,
            child: SafeArea(
              child: Center(
                child: SingleChildScrollView(
                  padding: const EdgeInsets.all(32),
                  child: Column(mainAxisSize: MainAxisSize.min, children: [
                    const IconBubble(Icons.lock_outline, color: AppColors.brand, size: 64),
                    const SizedBox(height: 20),
                    const Text('Ứng dụng đang khóa', style: TextStyle(fontSize: 20, fontWeight: FontWeight.w700)),
                    const SizedBox(height: 8),
                    Text('Xác nhận để tiếp tục xem chứng từ.', style: TextStyle(color: AppColors.muted)),
                    if (_message != null) ...[
                      const SizedBox(height: 12),
                      Text(_message!, textAlign: TextAlign.center, style: const TextStyle(color: AppColors.danger)),
                    ],
                    const SizedBox(height: 24),
                    FilledButton.icon(
                        key: const Key('unlock'),
                        onPressed: _unlock,
                        icon: const Icon(Icons.fingerprint),
                        label: const Text('Mở khóa')),
                    if (widget.onSignOut != null)
                      TextButton(
                          key: const Key('lockSignOut'), onPressed: widget.onSignOut, child: const Text('Đăng xuất')),
                  ]),
                ),
              ),
            ),
          ),
        ),
    ]);
  }
}
