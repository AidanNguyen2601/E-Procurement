import 'package:material_ui/material_ui.dart' hide Text;

import '../ui_text.dart';

import '../theme.dart';
import '../version.dart';
import '../widgets.dart';

/// Máy chủ không còn chấp nhận phiên bản này: chặn dùng cho đến khi cập nhật.
class UpdateRequiredScreen extends StatelessWidget {
  const UpdateRequiredScreen({super.key, required this.status, required this.onRetry});
  final VersionStatus status;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) => Scaffold(
        body: SafeArea(
          child: Center(
            child: SingleChildScrollView(
              padding: const EdgeInsets.all(32),
              child: Column(mainAxisSize: MainAxisSize.min, children: [
                const IconBubble(Icons.system_update, color: AppColors.brand, size: 64),
                const SizedBox(height: 20),
                const Text('Cần cập nhật ứng dụng', style: TextStyle(fontSize: 20, fontWeight: FontWeight.w700)),
                const SizedBox(height: 8),
                Text(
                    'Bạn đang dùng phiên bản $appVersion; hệ thống yêu cầu từ ${status.min} trở lên.'
                    '${status.url == null ? '' : '\nTải bản mới tại: ${status.url}'}',
                    textAlign: TextAlign.center,
                    style: TextStyle(color: AppColors.muted)),
                const SizedBox(height: 24),
                OutlinedButton(key: const Key('recheck'), onPressed: onRetry, child: const Text('Đã cập nhật – kiểm tra lại')),
              ]),
            ),
          ),
        ),
      );
}
