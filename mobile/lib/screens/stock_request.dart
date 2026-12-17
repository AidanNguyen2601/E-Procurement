import 'package:material_ui/material_ui.dart' hide Text;

import '../api.dart';
import '../format.dart';
import '../l10n.dart';
import '../theme.dart';
import '../ui_text.dart';
import '../widgets.dart';
import 'tabs.dart';

String _iso(DateTime d) => '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// Yêu cầu cấp phát từ kho của tôi; lập phiếu mới, mở xem, hủy khi chưa xuất.
class StockRequestListScreen extends StatelessWidget {
  const StockRequestListScreen({super.key, required this.api, required this.requireSignature});
  final Api api;
  final bool requireSignature;

  Future<bool> _cancel(BuildContext context, Map<String, dynamic> item) async {
    final reason = TextEditingController();
    final text = await showDialog<String>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text('${tr('Hủy yêu cầu')} ${item['number']}?'),
        content: TextField(key: const Key('cancelReason'), controller: reason, autofocus: true, decoration: InputDecoration(labelText: tr('Lý do hủy'))),
        actions: [
          TextButton(onPressed: () => Navigator.of(context).pop(), child: const Text('Đóng')),
          FilledButton(key: const Key('confirmCancel'), onPressed: () => Navigator.of(context).pop(reason.text.trim()), child: const Text('Hủy yêu cầu')),
        ],
      ),
    );
    if (text == null || !context.mounted) return false;
    String message;
    var done = false;
    try {
      final r = await api.submit('stock-requests/${item['id']}/cancel', {'reason': text}, label: '${tr('Hủy yêu cầu')} ${item['number']}');
      message = r == null ? tr('Mất mạng: đã lưu, sẽ tự gửi khi có mạng (xem ở «Chờ gửi»).') : '${r['message']}';
      done = true;
    } on ApiException catch (e) {
      message = e.message;
    }
    if (context.mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message)));
    return done;
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Yêu cầu cấp phát')),
        body: Loader<Map<String, dynamic>>(
          load: () => api.object('stock-requests', cache: false),
          builder: (context, data, reload) {
            final items = (data['items'] as List).cast<Map<String, dynamic>>();
            final warehouses = (data['warehouses'] as List).cast<Map<String, dynamic>>();
            return [
              FilledButton.icon(
                key: const Key('newStockRequest'),
                onPressed: warehouses.isEmpty
                    ? null
                    : () async {
                        final saved = await Navigator.of(context).push<bool>(MaterialPageRoute(builder: (_) => StockRequestFormScreen(api: api, warehouses: warehouses)));
                        if (saved == true) await reload();
                      },
                icon: const Icon(Icons.add),
                label: const Text('Lập yêu cầu cấp phát'),
              ),
              const SizedBox(height: 12),
              if (items.isEmpty) const Empty('Bạn chưa có yêu cầu cấp phát nào.', icon: Icons.inventory_2_outlined),
              for (final i in items)
                Card(
                  child: ListTile(
                    key: Key('request${i['id']}'),
                    title: Text('${i['title'] ?? i['number']}'),
                    subtitle: Text('${i['number']} · ${i['warehouse']} · ${i['lines']} ${tr('mặt hàng')} · ${day(i['date'] as String?)}\n${tr('${i['status']}')}'),
                    isThreeLine: true,
                    trailing: i['canCancel'] == true
                        ? IconButton(
                            key: Key('cancel${i['id']}'),
                            tooltip: tr('Hủy yêu cầu'),
                            icon: const Icon(Icons.close),
                            onPressed: () async {
                              if (await _cancel(context, i)) await reload();
                            })
                        : null,
                    onTap: () => openDocument(context, api, 'stock-request', i['id'] as int, requireSignature),
                  ),
                ),
            ];
          },
        ),
      );
}

class StockRequestFormScreen extends StatefulWidget {
  const StockRequestFormScreen({super.key, required this.api, required this.warehouses});
  final Api api;
  final List<Map<String, dynamic>> warehouses;

  @override
  State<StockRequestFormScreen> createState() => _StockRequestFormScreenState();
}

class _StockRequestFormScreenState extends State<StockRequestFormScreen> {
  late int _warehouse = widget.warehouses.first['id'] as int;
  DateTime _needed = DateTime.now();
  final _purpose = TextEditingController();
  final _search = TextEditingController();

  /// Mặt hàng đã nhập số, giữ lại khi tìm từ khóa khác
  final Map<int, (Map<String, dynamic>, TextEditingController)> _picked = {};
  List<Map<String, dynamic>> _found = const [];
  String? _error;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _purpose.dispose();
    _search.dispose();
    for (final p in _picked.values) {
      p.$2.dispose();
    }
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final found = await widget.api.list('stock-requests/items?warehouseId=$_warehouse&q=${Uri.encodeQueryComponent(_search.text.trim())}', cache: false);
      if (mounted) {
        setState(() {
          _found = found;
          _error = null;
        });
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  TextEditingController _qty(Map<String, dynamic> item) => (_picked[item['id'] as int] ??= (item, TextEditingController())).$2;

  Future<void> _submit() async {
    final lines = <Map<String, dynamic>>[];
    for (final p in _picked.entries) {
      final text = p.value.$2.text.trim();
      if (text.isEmpty) continue;
      final q = double.tryParse(text.replaceAll(',', '.'));
      if (q == null || q < 0) {
        setState(() => _error = '${p.value.$1['name']}: ${tr('số lượng không hợp lệ')}');
        return;
      }
      if (q > 0) lines.add({'itemId': p.key, 'quantity': q});
    }
    if (lines.isEmpty) {
      setState(() => _error = 'Nhập số lượng cho ít nhất một mặt hàng.');
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final r = await widget.api.submit('stock-requests', {'warehouseId': _warehouse, 'neededDate': _iso(_needed), 'purpose': _purpose.text.trim(), 'lines': lines},
          label: '${tr('Yêu cầu cấp phát')} ${_purpose.text.trim()}');
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(r == null ? tr('Mất mạng: đã lưu, sẽ tự gửi khi có mạng (xem ở «Chờ gửi»).') : '${r['message']}')));
      Navigator.of(context).pop(true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _pickDate() async {
    final now = DateTime.now();
    final d = await showDatePicker(context: context, initialDate: _needed, firstDate: DateTime(now.year, now.month, now.day), lastDate: now.add(const Duration(days: 365)));
    if (d != null) setState(() => _needed = d);
  }

  @override
  Widget build(BuildContext context) {
    final foundIds = {for (final i in _found) i['id'] as int};
    final shown = [
      // hàng đã nhập số nhưng không nằm trong kết quả tìm hiện tại vẫn hiện để không gửi nhầm mà không thấy
      for (final p in _picked.entries)
        if (!foundIds.contains(p.key) && p.value.$2.text.trim().isNotEmpty) p.value.$1,
      ..._found,
    ];
    return Scaffold(
      appBar: AppBar(title: const Text('Lập yêu cầu cấp phát')),
      bottomNavigationBar: SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: FilledButton(key: const Key('submitStockRequest'), onPressed: _busy ? null : _submit, child: const Text('Gửi yêu cầu')),
        ),
      ),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        if (_error != null) Padding(padding: const EdgeInsets.only(bottom: 8), child: Text(_error!, style: const TextStyle(color: AppColors.danger))),
        DropdownButtonFormField<int>(
          key: const Key('requestWarehouse'),
          initialValue: _warehouse,
          isExpanded: true,
          decoration: InputDecoration(labelText: tr('Kho')),
          items: [for (final w in widget.warehouses) DropdownMenuItem(value: w['id'] as int, child: Text('${w['name']}'))],
          onChanged: (v) {
            setState(() => _warehouse = v!);
            _load();
          },
        ),
        const SizedBox(height: 8),
        TextField(key: const Key('purpose'), controller: _purpose, maxLength: 500, decoration: InputDecoration(labelText: tr('Mục đích sử dụng'), counterText: '')),
        ListTile(
          contentPadding: EdgeInsets.zero,
          leading: const Icon(Icons.event_outlined),
          title: const Text('Ngày cần'),
          subtitle: Text(day(_iso(_needed))),
          onTap: _pickDate,
        ),
        TextField(
          key: const Key('searchItems'),
          controller: _search,
          textInputAction: TextInputAction.search,
          onSubmitted: (_) => _load(),
          decoration: InputDecoration(prefixIcon: const Icon(Icons.search), hintText: tr('Mã hoặc tên hàng')),
        ),
        const SizedBox(height: 8),
        if (shown.isEmpty) const Empty('Không có mặt hàng phù hợp.', icon: Icons.inventory_2_outlined),
        for (final i in shown)
          Card(
            child: Padding(
              padding: const EdgeInsets.all(12),
              child: Row(children: [
                Expanded(
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Text('${i['name']}', style: const TextStyle(fontWeight: FontWeight.w600)),
                    Text(foundIds.contains(i['id']) ? '${i['code']} · ${tr('kho còn')} ${quantity(i['onHand'] as num?)} ${i['unit']}' : '${i['code']} · ${i['unit']}'),
                  ]),
                ),
                const SizedBox(width: 8),
                SizedBox(
                  width: 88,
                  child: TextField(
                    key: Key('need${i['id']}'),
                    controller: _qty(i),
                    textAlign: TextAlign.end,
                    keyboardType: const TextInputType.numberWithOptions(decimal: true),
                    decoration: InputDecoration(hintText: tr('Xin')),
                  ),
                ),
              ]),
            ),
          ),
      ]),
    );
  }
}
