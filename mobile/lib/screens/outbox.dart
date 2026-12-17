import 'package:material_ui/material_ui.dart' hide Text;

import '../api.dart';
import '../format.dart';
import '../l10n.dart';
import '../theme.dart';
import '../ui_text.dart';
import '../widgets.dart';

/// Dải báo có thao tác chờ gửi / bị từ chối khi gửi lại; bấm để xem chi tiết
class OutboxBanner extends StatelessWidget {
  const OutboxBanner({super.key, required this.api});
  final Api api;

  @override
  Widget build(BuildContext context) => ValueListenableBuilder<int>(
        valueListenable: api.outboxCount,
        builder: (context, pending, _) => ValueListenableBuilder<int>(
          valueListenable: api.outboxFailed,
          builder: (context, failed, _) => pending == 0 && failed == 0
              ? const SizedBox.shrink()
              : Material(
                  color: (failed > 0 ? AppColors.danger : AppColors.info).withValues(alpha: 0.12),
                  child: InkWell(
                    key: const Key('outboxBanner'),
                    onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => OutboxScreen(api: api))),
                    child: Padding(
                      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
                      child: Row(children: [
                        Icon(failed > 0 ? Icons.error_outline : Icons.cloud_upload_outlined, size: 18, color: failed > 0 ? AppColors.danger : AppColors.info),
                        const SizedBox(width: 8),
                        Expanded(
                          child: Text(
                              [if (pending > 0) '$pending ${tr('thao tác chờ gửi')}', if (failed > 0) '$failed ${tr('thao tác bị từ chối')}'].join(' · '),
                              style: TextStyle(fontSize: 12.5, fontWeight: FontWeight.w600, color: failed > 0 ? AppColors.danger : AppColors.info)),
                        ),
                        const Icon(Icons.chevron_right, size: 18),
                      ]),
                    ),
                  ),
                ),
        ),
      );
}

/// Thao tác đã làm lúc mất mạng: đang chờ gửi, và các thao tác máy chủ từ chối khi gửi lại (kèm lý do)
class OutboxScreen extends StatefulWidget {
  const OutboxScreen({super.key, required this.api});
  final Api api;

  @override
  State<OutboxScreen> createState() => _OutboxScreenState();
}

class _OutboxScreenState extends State<OutboxScreen> {
  List<Map<String, dynamic>> _pending = const [], _failed = const [];
  bool _busy = false;
  String? _notice;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    final p = await widget.api.outbox(), f = await widget.api.failedOutbox();
    if (mounted) {
      setState(() {
        _pending = p;
        _failed = f;
      });
    }
  }

  Future<void> _retry() async {
    setState(() => _busy = true);
    final sent = await widget.api.flushOutbox();
    await _load();
    if (mounted) {
      setState(() {
        _busy = false;
        _notice = _pending.isEmpty ? '${tr('Đã gửi')} $sent ${tr('thao tác.')}' : tr('Chưa kết nối được máy chủ – sẽ tự thử lại.');
      });
    }
  }

  Widget _item(Map<String, dynamic> i, {String? error}) => Card(
        child: ListTile(
          title: Text('${i['label']}'),
          subtitle: Text(error == null ? dayTime(i['at'] as String?) : '${dayTime(i['at'] as String?)}\n$error'),
          isThreeLine: error != null,
          leading: Icon(error == null ? Icons.schedule : Icons.error_outline, color: error == null ? AppColors.info : AppColors.danger),
        ),
      );

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Chờ gửi')),
        body: ListView(padding: const EdgeInsets.all(16), children: [
          if (_notice != null) Padding(padding: const EdgeInsets.only(bottom: 8), child: Text(_notice!)),
          const SectionTitle('Đang chờ gửi'),
          if (_pending.isEmpty) const Empty('Không có thao tác nào chờ gửi.', icon: Icons.cloud_done_outlined),
          for (final i in _pending) _item(i),
          if (_pending.isNotEmpty)
            FilledButton.icon(key: const Key('retryOutbox'), onPressed: _busy ? null : _retry, icon: const Icon(Icons.refresh), label: const Text('Gửi ngay')),
          if (_failed.isNotEmpty) ...[
            const SizedBox(height: 16),
            const SectionTitle('Bị từ chối khi gửi lại'),
            const Text('Máy chủ không nhận các thao tác này (ví dụ đã có người xử lý, hết hàng). Làm lại trên ứng dụng hoặc web nếu cần.'),
            for (final i in _failed) _item(i, error: '${i['error']}'),
            OutlinedButton(
                key: const Key('clearFailed'),
                onPressed: () async {
                  await widget.api.clearFailedOutbox();
                  await _load();
                },
                child: const Text('Đã xem, xóa danh sách')),
          ],
        ]),
      );
}
