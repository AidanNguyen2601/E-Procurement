import 'package:material_ui/material_ui.dart';

import '../api.dart';
import '../format.dart';
import '../widgets.dart';
import 'document.dart';
import 'request_form.dart';

Future<bool> openDocument(BuildContext context, Api api, String type, int id, bool requireSignature) async {
  final changed = await Navigator.of(context).push<bool>(MaterialPageRoute(
      builder: (_) => DocumentScreen(api: api, type: type, id: id, requireSignature: requireSignature)));
  return changed == true;
}

class HomeTab extends StatelessWidget {
  const HomeTab({super.key, required this.api});
  final Api api;

  @override
  Widget build(BuildContext context) {
    return Loader<Map<String, dynamic>>(
      load: () => api.object('home'),
      builder: (context, data, _) {
        final theme = Theme.of(context);
        final tasks = (data['tasks'] as List).cast<Map<String, dynamic>>();
        final stats = (data['stats'] as List).cast<Map<String, dynamic>>();
        final half = (MediaQuery.of(context).size.width - 36) / 2;
        return [
          const SectionTitle('Việc cần làm'),
          if (tasks.isEmpty) const Empty('Không có việc đang chờ.'),
          for (final t in tasks)
            Card(
              child: ListTile(
                title: Text(t['label'] as String),
                trailing: Badge(
                  backgroundColor: t['alert'] == true ? theme.colorScheme.error : theme.colorScheme.primary,
                  label: Text('${t['count']}'),
                ),
              ),
            ),
          const SectionTitle('Số liệu'),
          Wrap(spacing: 4, runSpacing: 4, children: [
            for (final s in stats)
              SizedBox(
                width: half,
                child: Card(
                  child: Padding(
                    padding: const EdgeInsets.all(12),
                    child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text(s['title'] as String, style: theme.textTheme.bodySmall, maxLines: 2),
                      const SizedBox(height: 4),
                      Text(s['value'] as String,
                          style: theme.textTheme.titleLarge
                              ?.copyWith(color: s['alert'] == true ? theme.colorScheme.error : null)),
                    ]),
                  ),
                ),
              ),
          ]),
        ];
      },
    );
  }
}

const typeBadges = {
  'pr': 'PR',
  'po': 'PO',
  'rfq': 'BG',
  'da': 'CĐ',
  'tender-plan': 'KH',
  'tender-result': 'KQ',
  'selection-plan': 'LC',
  'prequalification': 'ST',
  'price-list': 'BGiá',
};

class ApprovalsTab extends StatelessWidget {
  const ApprovalsTab({super.key, required this.api, required this.requireSignature});
  final Api api;
  final bool requireSignature;

  @override
  Widget build(BuildContext context) {
    return Loader<Map<String, dynamic>>(
      load: () => api.object('approvals'),
      builder: (context, data, reload) {
        final items = (data['items'] as List).cast<Map<String, dynamic>>();
        final others = (data['others'] as List).cast<Map<String, dynamic>>();
        return [
          if (items.isEmpty) const Empty('Không có hồ sơ nào chờ bạn duyệt.'),
          for (final i in items)
            Card(
              child: ListTile(
                leading: CircleAvatar(child: Text(typeBadges[i['type']] ?? '?', style: const TextStyle(fontSize: 13))),
                title: Text('${i['urgent'] == true ? '⚠ ' : ''}${i['title'] ?? ''}',
                    maxLines: 3, overflow: TextOverflow.ellipsis),
                subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text('${i['number']} · ${i['subtitle']}', maxLines: 2, overflow: TextOverflow.ellipsis),
                  Text('${money(i['amount'] as num?)} · ${day(i['date'] as String?)}'),
                ]),
                isThreeLine: true,
                onTap: () async {
                  if (await openDocument(context, api, i['type'] as String, i['id'] as int, requireSignature)) {
                    await reload();
                  }
                },
              ),
            ),
          if (others.isNotEmpty) const SectionTitle('Làm trên web'),
          for (final o in others)
            ListTile(dense: true, title: Text(o['label'] as String), trailing: Text('${o['count']}')),
        ];
      },
    );
  }
}

class RequestsTab extends StatelessWidget {
  const RequestsTab({super.key, required this.api, required this.requireSignature});
  final Api api;
  final bool requireSignature;

  @override
  Widget build(BuildContext context) {
    return Loader<List<Map<String, dynamic>>>(
      load: () => api.list('purchase-requests/mine'),
      builder: (context, items, reload) => [
        Align(
          alignment: Alignment.centerRight,
          child: FilledButton.icon(
            key: const Key('newRequest'),
            onPressed: () async {
              final saved = await Navigator.of(context)
                  .push<bool>(MaterialPageRoute(builder: (_) => RequestFormScreen(api: api)));
              if (saved == true) await reload();
            },
            icon: const Icon(Icons.add),
            label: const Text('Tạo đề nghị'),
          ),
        ),
        if (items.isEmpty) const Empty('Bạn chưa có đề nghị mua hàng.'),
        for (final i in items)
          Card(
            child: ListTile(
              title: Text(i['title'] as String, maxLines: 3, overflow: TextOverflow.ellipsis),
              subtitle:
                  Text('${i['number']} · ${day(i['date'] as String?)}\n${money(i['amount'] as num?)} · ${i['status']}'),
              isThreeLine: true,
              onTap: () async {
                if (await openDocument(context, api, 'pr', i['id'] as int, requireSignature)) await reload();
              },
            ),
          ),
      ],
    );
  }
}

class NotificationsTab extends StatelessWidget {
  const NotificationsTab({super.key, required this.api, required this.requireSignature, required this.onRead});
  final Api api;
  final bool requireSignature;
  final VoidCallback onRead;

  @override
  Widget build(BuildContext context) {
    return Loader<List<Map<String, dynamic>>>(
      load: () => api.list('notifications'),
      builder: (context, items, reload) => [
        if (items.isEmpty) const Empty('Chưa có thông báo.'),
        if (items.any((n) => n['read'] != true))
          Align(
            alignment: Alignment.centerRight,
            child: TextButton(
              onPressed: () async {
                await api.markRead(0);
                onRead();
                await reload();
              },
              child: const Text('Đánh dấu đã đọc tất cả'),
            ),
          ),
        for (final n in items)
          Card(
            child: ListTile(
              title: Text(n['title'] as String,
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(fontWeight: n['read'] == true ? FontWeight.normal : FontWeight.bold)),
              subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                // nội dung thông báo có thể tới 1000 ký tự
                if (n['message'] != null) Text(n['message'] as String, maxLines: 3, overflow: TextOverflow.ellipsis),
                Text(dayTime(n['date'] as String?)),
              ]),
              onTap: () async {
                if (n['read'] != true) {
                  await api.markRead(n['id'] as int);
                  onRead();
                }
                if (context.mounted && n['type'] != null && n['documentId'] != null) {
                  await openDocument(context, api, n['type'] as String, n['documentId'] as int, requireSignature);
                }
                await reload();
              },
            ),
          ),
      ],
    );
  }
}
