import 'package:material_ui/material_ui.dart' hide Text;

import '../ui_text.dart';

import '../api.dart';
import '../format.dart';
import '../theme.dart';
import '../widgets.dart';
import 'document.dart';
import 'feed.dart';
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
  const HomeTab({super.key, required this.api, this.onReceive});
  final Api api;

  /// Mở màn hình nhận hàng (chỉ có khi tài khoản được lập phiếu nhận)
  final VoidCallback? onReceive;

  @override
  Widget build(BuildContext context) {
    return Loader<Map<String, dynamic>>(
      load: () => api.object('home'),
      builder: (context, data, _) {
        final tasks = (data['tasks'] as List).cast<Map<String, dynamic>>();
        final stats = (data['stats'] as List).cast<Map<String, dynamic>>();
        final half = (MediaQuery.of(context).size.width - 32 - 10) / 2;
        return [
          if (onReceive != null)
            Card(
              child: InkWell(
                key: const Key('receiveShortcut'),
                borderRadius: BorderRadius.circular(16),
                onTap: onReceive,
                child: const Padding(
                  padding: EdgeInsets.all(14),
                  child: Row(children: [
                    IconBubble(Icons.qr_code_scanner),
                    SizedBox(width: 12),
                    Expanded(child: Text('Nhận hàng: quét mã QR trên đơn và mã vạch hàng', style: TextStyle(fontWeight: FontWeight.w600))),
                    Icon(Icons.chevron_right),
                  ]),
                ),
              ),
            ),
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
              style: TextStyle(fontSize: 12, height: 1.35, color: AppColors.muted)),
        ]),
      ),
    );
  }
}

int _byDate(Map<String, dynamic> a, Map<String, dynamic> b) =>
    ('${a['date'] ?? ''}').compareTo('${b['date'] ?? ''}');
int _byAmount(Map<String, dynamic> a, Map<String, dynamic> b) =>
    ((b['amount'] as num?) ?? 0).compareTo((a['amount'] as num?) ?? 0);

class ApprovalsTab extends StatefulWidget {
  const ApprovalsTab({super.key, required this.api, required this.requireSignature});
  final Api api;
  final bool requireSignature;

  @override
  State<ApprovalsTab> createState() => _ApprovalsTabState();
}

class _ApprovalsTabState extends State<ApprovalsTab> {
  List<Map<String, dynamic>> _others = [];

  Future<List<Map<String, dynamic>>> _fetch(int take) async {
    final data = await widget.api.object('approvals?take=$take');
    _others = (data['others'] as List).cast<Map<String, dynamic>>();
    return (data['items'] as List).cast<Map<String, dynamic>>();
  }

  /// Còn nữa nếu có loại nào đã đủ số dòng đã xin.
  bool _hasMore(List<Map<String, dynamic>> items, int take) {
    final counts = <Object?, int>{};
    for (final i in items) {
      counts[i['type']] = (counts[i['type']] ?? 0) + 1;
    }
    return counts.values.any((n) => n >= take);
  }

  @override
  Widget build(BuildContext context) {
    final api = widget.api;
    return Feed(
      fetch: _fetch,
      keyOf: (i) => '${i['type']}:${i['id']}',
      hasMore: _hasMore,
      emptyText: 'Không có hồ sơ nào chờ bạn duyệt.',
      emptyIcon: Icons.task_alt,
      searchText: (i) => '${i['number']} ${i['title']} ${i['subtitle']}',
      filters: [
        FeedFilter('Tất cả', (_) => true),
        for (final g in kindGroups.entries) FeedFilter(g.key, (i) => g.value.contains(i['type'])),
      ],
      sorts: [
        FeedSort('Mặc định', (a, b) => 0),
        FeedSort('Mới nhất trước', (a, b) => _byDate(b, a)),
        const FeedSort('Cũ nhất trước', _byDate),
        const FeedSort('Số tiền lớn trước', _byAmount),
      ],
      itemBuilder: (context, item, state) => _ApprovalCard(
        item: item,
        state: state,
        onTap: () async {
          if (state.selecting) {
            state.toggle();
            return;
          }
          if (await openDocument(context, api, item['type'] as String, item['id'] as int, widget.requireSignature)) {
            await state.reload();
          }
        },
      ),
      footer: (context) => [
        if (_others.isNotEmpty) const SectionTitle('Làm trên web'),
        for (final o in _others)
          Card(
            child: Padding(
              padding: const EdgeInsets.all(14),
              child: Row(children: [
                Icon(Icons.computer_outlined, color: AppColors.muted),
                const SizedBox(width: 12),
                Expanded(child: Text(o['label'] as String)),
                Pill('${o['count']}', color: AppColors.muted),
              ]),
            ),
          ),
      ],
      bulkBar: (context, chosen, done) {
        final total = chosen.fold<num>(0, (s, i) => s + ((i['amount'] as num?) ?? 0));
        return FilledButton.icon(
          key: const Key('bulkApprove'),
          onPressed: () async {
            final message = await showModalBottomSheet<String>(
              useSafeArea: true,
              context: context,
              isScrollControlled: true,
              showDragHandle: true,
              builder: (_) => DecisionSheet(
                api: api,
                approve: true,
                title: 'Duyệt ${chosen.length} hồ sơ',
                requireComment: false,
                requireSignature: widget.requireSignature,
                submit: (comment, password, signKey) async {
                  var ok = 0;
                  final failed = <String>[];
                  for (final i in chosen) {
                    try {
                      await api.decide(i['type'] as String, i['id'] as int,
                          approve: true, comment: comment, password: password, signKey: signKey);
                      ok++;
                    } on ApiException catch (e) {
                      // sai mật khẩu ký thì dừng ngay để khỏi cộng dồn lần sai
                      if (e.status == 400 && ok == 0 && failed.isEmpty) rethrow;
                      failed.add('${i['number']}: ${e.message}');
                    }
                  }
                  final head = 'Đã duyệt $ok/${chosen.length} hồ sơ.';
                  return failed.isEmpty ? head : '$head Chưa duyệt được: ${failed.join('; ')}';
                },
              ),
            );
            if (message != null && context.mounted) {
              ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message), duration: const Duration(seconds: 6)));
              await done();
            }
          },
          icon: const Icon(Icons.done_all),
          label: Text(total > 0 ? 'Duyệt ${chosen.length} hồ sơ · ${money(total)}' : 'Duyệt ${chosen.length} hồ sơ'),
        );
      },
    );
  }
}

class _ApprovalCard extends StatelessWidget {
  const _ApprovalCard({required this.item, required this.onTap, required this.state});
  final Map<String, dynamic> item;
  final VoidCallback onTap;
  final FeedItemState state;

  @override
  Widget build(BuildContext context) {
    final kind = DocumentKind.of(item['type'] as String?);
    return Card(
      shape: state.selected
          ? RoundedRectangleBorder(
              borderRadius: BorderRadius.circular(16), side: const BorderSide(color: AppColors.brand, width: 2))
          : null,
      child: InkWell(
        onTap: onTap,
        onLongPress: state.toggle,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              IconBubble(state.selected ? Icons.check_circle : kind.icon,
                  color: state.selected ? AppColors.brand : kind.color, size: 34),
              const SizedBox(width: 10),
              Expanded(
                child: Wrap(spacing: 6, runSpacing: 4, children: [
                  Pill(kind.label, color: kind.color),
                  if (item['urgent'] == true) const Pill('Khẩn', color: AppColors.danger, solid: true),
                ]),
              ),
              if (!state.selecting) Icon(Icons.chevron_right, color: AppColors.muted),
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
                style: TextStyle(fontSize: 12.5, color: AppColors.muted, height: 1.4)),
            const SizedBox(height: 10),
            Wrap(
              alignment: WrapAlignment.spaceBetween,
              crossAxisAlignment: WrapCrossAlignment.center,
              spacing: 12,
              children: [
                if (item['amount'] != null)
                  Text(money(item['amount'] as num?),
                      style: TextStyle(fontSize: 16, fontWeight: FontWeight.w700, color: AppColors.brandText)),
                Text(day(item['date'] as String?), style: TextStyle(fontSize: 12, color: AppColors.muted)),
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
    final statuses = <String>{};
    return Feed(
      fetch: (take) async {
        final list = await api.list('purchase-requests/mine?take=$take');
        statuses
          ..clear()
          ..addAll(list.map((i) => '${i['status']}'));
        return list;
      },
      emptyText: 'Bạn chưa có đề nghị mua hàng.',
      emptyIcon: Icons.description_outlined,
      searchText: (i) => '${i['number']} ${i['title']} ${i['status']}',
      filters: [
        const FeedFilter('Tất cả', _all),
        FeedFilter('Nháp', (i) => _has(i, 'nháp', 'draft')),
        FeedFilter('Chờ duyệt', (i) => _has(i, 'chờ', 'await') || _has(i, 'chờ', 'pending')),
        FeedFilter('Đã duyệt', (i) => _has(i, 'đã duyệt', 'approved')),
        FeedFilter('Từ chối', (i) => _has(i, 'từ chối', 'reject')),
      ],
      sorts: [
        FeedSort('Mặc định', (a, b) => 0),
        FeedSort('Mới nhất trước', (a, b) => _byDate(b, a)),
        const FeedSort('Số tiền lớn trước', _byAmount),
      ],
      header: (context, reload) => [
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
      ],
      itemBuilder: (context, i, state) => Card(
        child: InkWell(
          onTap: () async {
            if (await openDocument(context, api, 'pr', i['id'] as int, requireSignature)) await state.reload();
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
                  style: TextStyle(fontSize: 12.5, color: AppColors.muted)),
              const SizedBox(height: 10),
              Wrap(
                alignment: WrapAlignment.spaceBetween,
                crossAxisAlignment: WrapCrossAlignment.center,
                spacing: 12,
                runSpacing: 6,
                children: [
                  Pill(i['status'] as String, color: statusColor(i['status'] as String?)),
                  Text(money(i['amount'] as num?), style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w700)),
                ],
              ),
            ]),
          ),
        ),
      ),
    );
  }
}

bool _all(Map<String, dynamic> _) => true;

/// Trạng thái chứa một trong các từ khóa (tiếng Việt hoặc tiếng Anh, tùy ngôn ngữ máy chủ trả về).
bool _has(Map<String, dynamic> i, String vi, String en) {
  final s = '${i['status']}'.toLowerCase();
  return s.contains(vi) || s.contains(en);
}

class NotificationsTab extends StatelessWidget {
  const NotificationsTab({super.key, required this.api, required this.requireSignature, required this.onRead});
  final Api api;
  final bool requireSignature;
  final VoidCallback onRead;

  @override
  Widget build(BuildContext context) {
    return Feed(
      fetch: (take) => api.list('notifications?take=$take'),
      emptyText: 'Chưa có thông báo.',
      emptyIcon: Icons.notifications_none,
      searchText: (n) => '${n['title']} ${n['message']}',
      filters: [
        const FeedFilter('Tất cả', _all),
        FeedFilter('Chưa đọc', (n) => n['read'] != true),
        FeedFilter('Liên quan hồ sơ', (n) => n['type'] != null),
      ],
      sorts: [
        FeedSort('Mới nhất trước', (a, b) => 0),
        FeedSort('Cũ nhất trước', (a, b) => _byDate(a, b)),
      ],
      header: (context, reload) => [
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
      ],
      itemBuilder: (context, n, state) => Card(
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
            await state.reload();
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
                        style: TextStyle(fontSize: 13, color: AppColors.muted)),
                  const SizedBox(height: 4),
                  Text(dayTime(n['date'] as String?), style: TextStyle(fontSize: 11.5, color: AppColors.muted)),
                ]),
              ),
            ]),
          ),
        ),
      ),
    );
  }
}
