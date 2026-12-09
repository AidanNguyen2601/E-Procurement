import 'package:material_ui/material_ui.dart' hide Text;

import '../ui_text.dart';

import '../api.dart';
import '../format.dart';
import '../theme.dart';
import '../widgets.dart';

/// Các thiết bị đang đăng nhập bằng tài khoản này; thu hồi thiết bị bị mất hoặc không còn dùng.
class DevicesScreen extends StatefulWidget {
  const DevicesScreen({super.key, required this.api, required this.onSignedOutHere});
  final Api api;

  /// Gọi khi người dùng thu hồi chính thiết bị đang cầm (tương đương đăng xuất).
  final VoidCallback onSignedOutHere;

  @override
  State<DevicesScreen> createState() => _DevicesScreenState();
}

class _DevicesScreenState extends State<DevicesScreen> {
  late Future<List<Map<String, dynamic>>> _future = widget.api.sessions();

  void _reload() {
    final next = widget.api.sessions();
    setState(() {
      _future = next;
    });
  }

  Future<void> _revoke(Map<String, dynamic> device) async {
    final current = device['current'] == true;
    final yes = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(current ? 'Đăng xuất thiết bị này?' : 'Thu hồi thiết bị?'),
        content: Text(current
            ? 'Bạn sẽ phải đăng nhập lại trên thiết bị này.'
            : '“${device['device']}” sẽ bị đăng xuất ngay và phải đăng nhập lại.'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text('Huỷ')),
          FilledButton(
              key: const Key('confirmRevoke'),
              onPressed: () => Navigator.pop(context, true),
              child: const Text('Đồng ý')),
        ],
      ),
    );
    if (yes != true) return;
    try {
      await widget.api.revokeSession(device['id'] as int);
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
      return;
    }
    if (current) {
      await widget.api.forget();
      widget.onSignedOutHere();
    } else {
      _reload();
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Thiết bị đăng nhập')),
      body: FutureBuilder<List<Map<String, dynamic>>>(
        future: _future,
        builder: (context, snapshot) {
          if (snapshot.connectionState != ConnectionState.done) return const Center(child: CircularProgressIndicator());
          if (snapshot.hasError) return ErrorState(message: '${snapshot.error}', retry: _reload);
          final devices = snapshot.data!;
          return ListView(padding: const EdgeInsets.all(16), children: [
            Text('Thiết bị mất hoặc không còn dùng nên được thu hồi ngay để không ai vào được tài khoản của bạn.',
                style: TextStyle(color: AppColors.muted, fontSize: 13)),
            const SizedBox(height: 12),
            for (final d in devices)
              Card(
                child: Padding(
                  padding: const EdgeInsets.all(14),
                  child: Row(children: [
                    IconBubble(Icons.smartphone, color: d['current'] == true ? AppColors.success : AppColors.brand),
                    const SizedBox(width: 12),
                    Expanded(
                      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                        Wrap(spacing: 8, crossAxisAlignment: WrapCrossAlignment.center, children: [
                          Text('${d['device']}', style: const TextStyle(fontWeight: FontWeight.w600)),
                          if (d['current'] == true) const Pill('Thiết bị này', color: AppColors.success),
                        ]),
                        Text('Dùng lần cuối ${dayTime(d['lastUsed'] as String?)}',
                            style: TextStyle(fontSize: 12.5, color: AppColors.muted)),
                        Text('Đăng nhập ${dayTime(d['created'] as String?)}',
                            style: TextStyle(fontSize: 12.5, color: AppColors.muted)),
                      ]),
                    ),
                    TextButton(
                      key: Key('revoke${d['id']}'),
                      style: TextButton.styleFrom(foregroundColor: AppColors.danger),
                      onPressed: () => _revoke(d),
                      child: Text(d['current'] == true ? 'Đăng xuất' : 'Thu hồi'),
                    ),
                  ]),
                ),
              ),
          ]);
        },
      ),
    );
  }
}
