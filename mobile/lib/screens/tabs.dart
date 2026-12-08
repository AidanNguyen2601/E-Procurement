import 'package:material_ui/material_ui.dart';

import '../api.dart';
import '../format.dart';
import '../theme.dart';
import '../widgets.dart';
import 'document.dart';
import 'request_form.dart';

Future<bool> openDocument(BuildContext context, Api api, String type, int id, bool requireSignature) async {
  final changed = await Navigator.of(context).push<bool>(MaterialPageRoute(
      builder: (_) => DocumentScreen(api: api, type: type, id: id, requireSignature: requireSignature)));
  return changed == true;
}

const _statIcons = {
  'kpi-approvals': Icons.task_alt,
  'kpi-pr-waiting': Icons.assignment_outlined,
  'kpi-open-rfq': Icons.request_quote_outlined,
  'kpi-late-po': Icons.local_shipping_outlined,
  'kpi-invoice-overdue': Icons.receipt_long_outlined,
  'kpi-spend-month': Icons.calendar_month_outlined,
  'kpi-spend-ytd': Icons.trending_up,
  'kpi-savings': Icons.savings_outlined,
};

class HomeTab extends StatelessWidget {
  const HomeTab({super.key, required this.api});
  final Api api;

  @override
  Widget build(BuildContext context) {
    return Loader<Map<String, dynamic>>(
      load: () => api.object('home'),
      builder: (context, data, _) {
        final tasks = (data['tasks'] as List).cast<Map<String, dynamic>>();
        final stats = (data['stats'] as List).cast<Map<String, dynamic>>();
        final half = (MediaQuery.of(context).size.width - 32 - 10) / 2;
        return [
          const SectionTitle('Việc cần làm'),
          if (tasks.isEmpty)
            const Card(
              child: Padding(
                padding: EdgeInsets.all(16),
                child: Row(children: [
                  IconBubble(Icons.check_circle_outline, color: AppColors.success),
                  SizedBox(width: 12),
                  Expanded(child: Text('Không có việc đang chờ.')),
                ]),
              ),
            ),
          for (final t in tasks) _TaskCard(t),
          const SectionTitle('Số liệu'),
          Wrap(spacing: 10, runSpacing: 10, children: [
            for (final s in stats) SizedBox(width: half, child: _StatCard(s)),
          ]),
        ];
      },
    );
  }
}

class _TaskCard extends StatelessWidget {
  const _TaskCard(this.task);
  final Map<String, dynamic> task;

  @override
  Widget build(BuildContext context) {
    final color = task['alert'] == true ? AppColors.danger : AppColors.brand;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Row(children: [
          IconBubble(task['alert'] == true ? Icons.priority_high : Icons.pending_actions_outlined, color: color),
          const SizedBox(width: 12),
          Expanded(child: Text(task['label'] as String, style: const TextStyle(fontWeight: FontWeight.w500))),
          const SizedBox(width: 8),
          Pill('${task['count']}', color: color, solid: true),
        ]),
      ),
    );
  }
}

class _StatCard extends StatelessWidget {
  const _StatCard(this.stat);
  final Map<String, dynamic> stat;

  @override
  Widget build(BuildContext context) {
    final alert = stat['alert'] == true;
    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          IconBubble(_statIcons[stat['key']] ?? Icons.insights_outlined,
              color: alert ? AppColors.danger : AppColors.brand, size: 36),
          const SizedBox(height: 10),
          Text(stat['value'] as String,
              style: TextStyle(fontSize: 20, fontWeight: FontWeight.w700, color: alert ? AppColors.danger : null)),
          const SizedBox(height: 2),
          // luôn chiếm hai dòng để các ô cùng hàng cao bằng nhau
          Text('${stat['title']}\n',
              maxLines: 2,
              overflow: TextOverflow.ellipsis,
              style: const TextStyle(fontSize: 12, height: 1.35, color: AppColors.muted)),
        ]),
      ),
    );
  }
}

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
          if (items.isEmpty) const Empty('Không có hồ sơ nào chờ bạn duyệt.', icon: Icons.task_alt),
          if (items.isNotEmpty) SectionTitle('${items.length} hồ sơ chờ bạn'),
          for (final i in items)
            _ApprovalCard(
              item: i,
              onTap: () async {
                if (await openDocument(context, api, i['type'] as String, i['id'] as int, requireSignature)) {
                  await reload();
                }
              },
            ),
          if (others.isNotEmpty) const SectionTitle('Làm trên web'),
          for (final o in others)
            Card(
              child: Padding(
                padding: const EdgeInsets.all(14),
                child: Row(children: [
                  const Icon(Icons.computer_outlined, color: AppColors.muted),
                  const SizedBox(width: 12),
                  Expanded(child: Text(o['label'] as String)),
                  Pill('${o['count']}', color: AppColors.muted),
                ]),
              ),
            ),
        ];
      },
    );
  }
}

class _ApprovalCard extends StatelessWidget {
  const _ApprovalCard({required this.item, required this.onTap});
  final Map<String, dynamic> item;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final kind = DocumentKind.of(item['type'] as String?);
    return Card(
      child: InkWell(
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              IconBubble(kind.icon, color: kind.color, size: 34),
              const SizedBox(width: 10),
              Expanded(
                child: Wrap(spacing: 6, runSpacing: 4, children: [
                  Pill(kind.label, color: kind.color),
                  if (item['urgent'] == true) const Pill('Khẩn', color: AppColors.danger, solid: true),
                ]),
              ),
              const Icon(Icons.chevron_right, color: AppColors.muted),
            ]),
            const SizedBox(height: 10),
            Text(item['title'] as String? ?? '',
                maxLines: 3,
                overflow: TextOverflow.ellipsis,
                style: const TextStyle(fontSize: 15.5, fontWeight: FontWeight.w600, height: 1.35)),
            const SizedBox(height: 3),
            Text('${item['number']} · ${item['subtitle']}',
                maxLines: 2,
                overflow: TextOverflow.ellipsis,
                style: const TextStyle(fontSize: 12.5, color: AppColors.muted, height: 1.4)),
            const SizedBox(height: 10),
            Wrap(
              alignment: WrapAlignment.spaceBetween,
              crossAxisAlignment: WrapCrossAlignment.center,
              spacing: 12,
              children: [
                if (item['amount'] != null)
                  Text(money(item['amount'] as num?),
                      style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w700, color: AppColors.brandDark)),
                Text(day(item['date'] as String?), style: const TextStyle(fontSize: 12, color: AppColors.muted)),
              ],
            ),
          ]),
        ),
      ),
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
        FilledButton.icon(
          key: const Key('newRequest'),
          onPressed: () async {
            final saved =
                await Navigator.of(context).push<bool>(MaterialPageRoute(builder: (_) => RequestFormScreen(api: api)));
            if (saved == true) await reload();
          },
          icon: const Icon(Icons.add),
          label: const Text('Tạo đề nghị'),
        ),
        const SizedBox(height: 12),
        if (items.isEmpty) const Empty('Bạn chưa có đề nghị mua hàng.', icon: Icons.description_outlined),
        for (final i in items)
          Card(
            child: InkWell(
              onTap: () async {
                if (await openDocument(context, api, 'pr', i['id'] as int, requireSignature)) await reload();
              },
              child: Padding(
                padding: const EdgeInsets.all(14),
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(i['title'] as String,
                      maxLines: 3,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w600, height: 1.35)),
                  const SizedBox(height: 3),
                  Text('${i['number']} · ${day(i['date'] as String?)}',
                      style: const TextStyle(fontSize: 12.5, color: AppColors.muted)),
                  const SizedBox(height: 10),
                  Wrap(
                    alignment: WrapAlignment.spaceBetween,
                    crossAxisAlignment: WrapCrossAlignment.center,
                    spacing: 12,
                    runSpacing: 6,
                    children: [
                      Pill(i['status'] as String, color: statusColor(i['status'] as String?)),
                      Text(money(i['amount'] as num?),
                          style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w700)),
                    ],
                  ),
                ]),
              ),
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
        if (items.isEmpty) const Empty('Chưa có thông báo.', icon: Icons.notifications_none),
        if (items.any((n) => n['read'] != true))
          Align(
            alignment: Alignment.centerRight,
            child: TextButton.icon(
              onPressed: () async {
                await api.markRead(0);
                onRead();
                await reload();
              },
              icon: const Icon(Icons.done_all, size: 18),
              label: const Text('Đánh dấu đã đọc tất cả'),
            ),
          ),
        for (final n in items)
          Card(
            color: n['read'] == true ? AppColors.surface : AppColors.brandSoft,
            child: InkWell(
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
              child: Padding(
                padding: const EdgeInsets.all(14),
                child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  IconBubble(n['type'] == null ? Icons.notifications_none : DocumentKind.of(n['type'] as String?).icon,
                      color: n['read'] == true ? AppColors.muted : AppColors.brand, size: 36),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text(n['title'] as String,
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(fontWeight: n['read'] == true ? FontWeight.w500 : FontWeight.w700)),
                      // nội dung thông báo có thể tới 1000 ký tự
                      if (n['message'] != null)
                        Text(n['message'] as String,
                            maxLines: 3,
                            overflow: TextOverflow.ellipsis,
                            style: const TextStyle(fontSize: 13, color: AppColors.muted)),
                      const SizedBox(height: 4),
                      Text(dayTime(n['date'] as String?),
                          style: const TextStyle(fontSize: 11.5, color: AppColors.muted)),
                    ]),
                  ),
                ]),
              ),
            ),
          ),
      ],
    );
  }
}
