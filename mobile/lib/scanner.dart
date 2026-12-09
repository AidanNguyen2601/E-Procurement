import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart' hide Text;
import 'package:mobile_scanner/mobile_scanner.dart';

import 'l10n.dart';
import 'theme.dart';
import 'ui_text.dart';

/// Kết quả xử lý một mã quét: hiện [message] (xanh khi [ok], đỏ khi không) và đóng màn hình quét nếu [close].
class ScanFeedback {
  const ScanFeedback(this.message, {this.ok = true, this.close = false});
  final String message;
  final bool ok;
  final bool close;
}

/// Dựng khung hình camera; gọi `onCode` mỗi khi đọc được một mã. Tách ra để kiểm thử không cần camera thật.
typedef CameraBuilder = Widget Function(BuildContext context, void Function(String code) onCode, TorchControl torch);

/// Bật / tắt đèn pin của camera.
class TorchControl {
  Future<void> Function()? toggle;
}

/// Màn hình quét mã vạch / QR. Quét liên tục (mỗi mã gọi [onCode]) cho tới khi người dùng đóng hoặc [onCode] trả `close`.
/// Luôn có ô nhập tay: dùng khi mã bị mờ, khi chưa cấp quyền camera hoặc khi máy không có camera.
class ScanScreen extends StatefulWidget {
  const ScanScreen({super.key, required this.title, required this.onCode, this.hint, this.cameraBuilder});
  final String title;
  final String? hint;
  final Future<ScanFeedback> Function(String code) onCode;
  final CameraBuilder? cameraBuilder;

  @override
  State<ScanScreen> createState() => _ScanScreenState();
}

class _ScanScreenState extends State<ScanScreen> {
  final TorchControl _torch = TorchControl();
  ScanFeedback? _last;
  String? _lastCode;
  DateTime _lastAt = DateTime.fromMillisecondsSinceEpoch(0);
  bool _busy = false;
  int _count = 0;

  Future<void> _handle(String raw, {bool manual = false}) async {
    final code = raw.trim();
    if (code.isEmpty || _busy) return;
    // camera đọc cùng một mã nhiều lần liên tiếp: chỉ tính một lần, trừ khi người dùng đã dời mã đi (>2 giây)
    final now = DateTime.now();
    if (!manual && code == _lastCode && now.difference(_lastAt) < const Duration(seconds: 2)) return;
    _lastCode = code;
    _lastAt = now;
    _busy = true;
    ScanFeedback result;
    try {
      result = await widget.onCode(code);
    } catch (e) {
      result = ScanFeedback(e.toString(), ok: false);
    }
    _busy = false;
    if (!mounted) return;
    HapticFeedback.mediumImpact();
    if (result.close) {
      Navigator.of(context).pop();
      return;
    }
    setState(() {
      _last = result;
      if (result.ok) _count++;
    });
  }

  Future<void> _typeCode() async {
    final controller = TextEditingController();
    final code = await showDialog<String>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Nhập mã'),
        content: TextField(
          key: const Key('manualCode'),
          controller: controller,
          autofocus: true,
          decoration: InputDecoration(hintText: tr('Mã vạch, mã hàng hoặc số đơn hàng')),
          onSubmitted: (v) => Navigator.pop(ctx, v),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx), child: const Text('Hủy')),
          FilledButton(key: const Key('manualOk'), onPressed: () => Navigator.pop(ctx, controller.text), child: const Text('Tra mã')),
        ],
      ),
    );
    if (code != null) await _handle(code, manual: true);
  }

  Widget _defaultCamera(BuildContext context, void Function(String) onCode, TorchControl torch) =>
      _LiveCamera(onCode: onCode, torch: torch, onTypeCode: _typeCode);

  @override
  Widget build(BuildContext context) {
    final camera = (widget.cameraBuilder ?? _defaultCamera)(context, _handle, _torch);
    final last = _last;
    return Scaffold(
      backgroundColor: Colors.black,
      appBar: AppBar(
        title: Text(widget.title),
        actions: [
          IconButton(
              key: const Key('torch'), tooltip: tr('Đèn pin'), icon: const Icon(Icons.flashlight_on_outlined), onPressed: () => _torch.toggle?.call()),
          IconButton(key: const Key('typeCode'), tooltip: tr('Nhập mã'), icon: const Icon(Icons.keyboard_outlined), onPressed: _typeCode),
        ],
      ),
      body: Stack(children: [
        Positioned.fill(child: camera),
        // khung ngắm
        Center(
          child: IgnorePointer(
            child: Container(
              width: 260,
              height: 260,
              decoration: BoxDecoration(border: Border.all(color: Colors.white70, width: 2), borderRadius: BorderRadius.circular(16)),
            ),
          ),
        ),
        Positioned(
          left: 16,
          right: 16,
          bottom: 24,
          child: SafeArea(
            child: DecoratedBox(
              decoration: BoxDecoration(color: Colors.black54, borderRadius: BorderRadius.circular(16)),
              child: Padding(
                padding: const EdgeInsets.all(12),
                child: Column(mainAxisSize: MainAxisSize.min, children: [
              if (widget.hint != null)
                Text(widget.hint!, textAlign: TextAlign.center, style: const TextStyle(color: Colors.white, fontSize: 14)),
              if (last != null) ...[
                const SizedBox(height: 10),
                Container(
                  key: const Key('scanFeedback'),
                  width: double.infinity,
                  padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
                  decoration: BoxDecoration(color: last.ok ? AppColors.success : AppColors.danger, borderRadius: BorderRadius.circular(12)),
                  child: Text(last.message, style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w600)),
                ),
              ],
              if (_count > 0)
                Padding(
                    padding: const EdgeInsets.only(top: 8),
                    child: Text('${tr('Đã quét')}: $_count', style: const TextStyle(color: Colors.white70, fontSize: 13))),
              const SizedBox(height: 10),
              FilledButton.icon(key: const Key('scanDone'), onPressed: () => Navigator.of(context).pop(), icon: const Icon(Icons.check), label: const Text('Xong')),
                ]),
              ),
            ),
          ),
        ),
      ]),
    );
  }
}

class _LiveCamera extends StatefulWidget {
  const _LiveCamera({required this.onCode, required this.torch, required this.onTypeCode});
  final void Function(String) onCode;
  final TorchControl torch;
  final VoidCallback onTypeCode;

  @override
  State<_LiveCamera> createState() => _LiveCameraState();
}

class _LiveCameraState extends State<_LiveCamera> {
  final MobileScannerController _controller = MobileScannerController(detectionSpeed: DetectionSpeed.noDuplicates, detectionTimeoutMs: 400);

  @override
  void initState() {
    super.initState();
    widget.torch.toggle = _controller.toggleTorch;
  }

  @override
  void dispose() {
    widget.torch.toggle = null;
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => MobileScanner(
        controller: _controller,
        onDetect: (capture) {
          for (final b in capture.barcodes) {
            final v = b.rawValue;
            if (v != null && v.isNotEmpty) {
              widget.onCode(v);
              break;
            }
          }
        },
        errorBuilder: (context, error) => Center(
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              const Icon(Icons.no_photography_outlined, color: Colors.white70, size: 48),
              const SizedBox(height: 12),
              Text(
                  error.errorCode == MobileScannerErrorCode.permissionDenied
                      ? 'Chưa cấp quyền dùng camera. Cấp quyền trong Cài đặt của máy hoặc bấm nhập mã.'
                      : 'Không mở được camera. Bấm nhập mã để tiếp tục.',
                  textAlign: TextAlign.center,
                  style: const TextStyle(color: Colors.white)),
              const SizedBox(height: 12),
              OutlinedButton(onPressed: widget.onTypeCode, child: const Text('Nhập mã')),
            ]),
          ),
        ),
      );
}
