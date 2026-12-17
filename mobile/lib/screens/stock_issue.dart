import 'package:material_ui/material_ui.dart' hide Text;

import '../api.dart';
import '../format.dart';
import '../l10n.dart';
import '../theme.dart';
import '../ui_text.dart';
import '../widgets.dart';

/// Phiếu cấp phát đã duyệt, chờ xuất kho.
class StockIssueListScreen extends StatelessWidget {
  const StockIssueListScreen({super.key, required this.api});
  final Api api;

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Xuất kho theo phiếu')),
        body: Loader<List<Map<String, dynamic>>>(
          load: () => api.list('stock-requests/to-issue', cache: false),
          builder: (context, items, reload) => [
            if (items.isEmpty) const Empty('Không có phiếu nào chờ xuất kho.', icon: Icons.inventory_2_outlined),
            for (final i in items)
              Card(
                child: ListTile(
                  key: Key('toIssue${i['id']}'),
                  title: Text('${i['title'] ?? i['number']}'),
                  subtitle: Text('${i['number']} · ${i['who']} · ${i['department']}\n${i['warehouse']} · ${tr('cần ngày')} ${day(i['date'] as String?)}'),
                  isThreeLine: true,
                  trailing: const Icon(Icons.chevron_right),
                  onTap: () async {
                    final done = await Navigator.of(context).push<bool>(MaterialPageRoute(builder: (_) => StockIssueScreen(api: api, id: i['id'] as int)));
                    if (done == true) await reload();
                  },
                ),
              ),
          ],
        ),
      );
}

/// Xuất kho một phiếu: sửa số xuất (kho thiếu được xuất ít hơn), chọn lô hoặc để tự chia theo hạn dùng.
class StockIssueScreen extends StatefulWidget {
  const StockIssueScreen({super.key, required this.api, required this.id});
  final Api api;
  final int id;

  @override
  State<StockIssueScreen> createState() => _StockIssueScreenState();
}

class _StockIssueScreenState extends State<StockIssueScreen> {
  Map<String, dynamic>? _data;
  final Map<int, TextEditingController> _qty = {};
  final Map<int, String> _lot = {};
  String? _error;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    for (final c in _qty.values) {
      c.dispose();
    }
    super.dispose();
  }

  List<Map<String, dynamic>> get _lines => (_data?['lines'] as List?)?.cast<Map<String, dynamic>>() ?? const [];

  Future<void> _load() async {
    try {
      final data = await widget.api.object('stock-requests/${widget.id}/issue', cache: false);
      if (!mounted) return;
      for (final l in (data['lines'] as List).cast<Map<String, dynamic>>()) {
        final req = (l['requested'] as num).toDouble(), have = (l['onHand'] as num).toDouble();
        _qty.putIfAbsent(l['id'] as int, () => TextEditingController(text: quantity(req < have ? req : (have > 0 ? have : 0))));
        _lot.putIfAbsent(l['id'] as int, () => data['auto'] as String);
      }
      setState(() {
        _data = data;
        _error = null;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _submit() async {
    final lines = <Map<String, dynamic>>[];
    for (final l in _lines) {
      final q = double.tryParse(_qty[l['id'] as int]!.text.trim().replaceAll(',', '.'));
      if (q == null || q < 0) {
        setState(() => _error = '${l['name']}: ${tr('số lượng không hợp lệ')}');
        return;
      }
      lines.add({'lineId': l['id'], 'quantity': q, 'lot': _lot[l['id'] as int]});
    }
    final yes = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Xuất kho theo phiếu này?'),
        content: const Text('Tồn kho sẽ giảm ngay.'),
        actions: [
          TextButton(onPressed: () => Navigator.of(context).pop(false), child: const Text('Hủy')),
          FilledButton(key: const Key('confirmIssue'), onPressed: () => Navigator.of(context).pop(true), child: const Text('Xuất kho')),
        ],
      ),
    );
    if (yes != true || !mounted) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final r = await widget.api.submit('stock-requests/${widget.id}/issue', {'lines': lines}, label: '${tr('Xuất kho theo phiếu')} ${_data?['number'] ?? ''}');
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(r == null ? tr('Mất mạng: đã lưu, sẽ tự gửi khi có mạng (xem ở «Chờ gửi»).') : '${r['message']}')));
      Navigator.of(context).pop(true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final data = _data;
    return Scaffold(
      appBar: AppBar(title: Text(data == null ? 'Xuất kho theo phiếu' : '${data['number']}')),
      bottomNavigationBar: data == null
          ? null
          : SafeArea(child: Padding(padding: const EdgeInsets.all(12), child: FilledButton(key: const Key('submitIssue'), onPressed: _busy ? null : _submit, child: const Text('Xuất kho')))),
      body: data == null
          ? (_error == null ? const Center(child: CircularProgressIndicator()) : ErrorState(message: _error!, retry: _load))
          : ListView(padding: const EdgeInsets.all(16), children: [
              Text('${data['title'] ?? ''} · ${data['department']} · ${data['warehouse']}'),
              if (_error != null) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!, style: const TextStyle(color: AppColors.danger))),
              const SizedBox(height: 8),
              for (final l in _lines)
                Card(
                  child: Padding(
                    padding: const EdgeInsets.all(12),
                    child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text('${l['name']}', style: const TextStyle(fontWeight: FontWeight.w600)),
                      Text('${tr('Xin')} ${quantity(l['requested'] as num)} ${l['unit']} · ${tr('kho còn')} ${quantity(l['onHand'] as num)}'),
                      const SizedBox(height: 8),
                      Row(children: [
                        SizedBox(
                          width: 96,
                          child: TextField(
                            key: Key('issue${l['id']}'),
                            controller: _qty[l['id'] as int],
                            textAlign: TextAlign.end,
                            keyboardType: const TextInputType.numberWithOptions(decimal: true),
                            decoration: InputDecoration(labelText: tr('SL xuất')),
                          ),
                        ),
                        const SizedBox(width: 12),
                        if ((l['lots'] as List).isNotEmpty)
                          Expanded(
                            child: DropdownButtonFormField<String>(
                              key: Key('lot${l['id']}'),
                              initialValue: _lot[l['id'] as int],
                              isExpanded: true,
                              decoration: InputDecoration(labelText: tr('Lô xuất')),
                              items: [
                                DropdownMenuItem(value: data['auto'] as String, child: const Text('Tự chọn theo hạn dùng')),
                                for (final x in (l['lots'] as List).cast<Map<String, dynamic>>())
                                  DropdownMenuItem(
                                      value: x['key'] as String,
                                      child: Text('${x['lotNo'] ?? '–'} · ${day(x['expiry'] as String?)} (${quantity(x['qty'] as num)})${x['expired'] == true ? ' · ${tr('hết hạn')}' : ''}')),
                                DropdownMenuItem(value: data['none'] as String, child: const Text('Không ghi lô')),
                              ],
                              onChanged: (v) => setState(() => _lot[l['id'] as int] = v!),
                            ),
                          ),
                      ]),
                    ]),
                  ),
                ),
            ]),
    );
  }
}
