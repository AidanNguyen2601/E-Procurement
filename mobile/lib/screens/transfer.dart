import 'package:material_ui/material_ui.dart' hide Text;

import '../api.dart';
import '../l10n.dart';
import '../scanner.dart';
import '../theme.dart';
import '../ui_text.dart';
import '../widgets.dart';

String _plain(double v) => v == v.roundToDouble() ? v.round().toString() : v.toString();

/// Chuyển hàng giữa hai kho: chọn kho đi / đến, quét mã hàng (mỗi lần cộng 1) hoặc sửa số, lập phiếu chuyển.
class TransferScreen extends StatefulWidget {
  const TransferScreen({super.key, required this.api, required this.warehouses, this.cameraBuilder});
  final Api api;
  final List<Map<String, dynamic>> warehouses;
  final CameraBuilder? cameraBuilder;

  @override
  State<TransferScreen> createState() => _TransferScreenState();
}

class _Line {
  _Line(this.item, double qty) : qty = TextEditingController(text: _plain(qty));
  final Map<String, dynamic> item;
  final TextEditingController qty;
}

class _TransferScreenState extends State<TransferScreen> {
  late int _from = widget.warehouses.first['id'] as int;
  late int _to = widget.warehouses.length > 1 ? widget.warehouses[1]['id'] as int : _from;
  final List<_Line> _lines = [];
  String? _error;
  bool _busy = false;

  @override
  void dispose() {
    for (final l in _lines) {
      l.qty.dispose();
    }
    super.dispose();
  }

  Future<ScanFeedback> _add(String raw) async {
    final code = raw.trim();
    for (final l in _lines) {
      if (l.item['code'] == code || l.item['barcode'] == code) {
        l.qty.text = _plain((double.tryParse(l.qty.text.replaceAll(',', '.')) ?? 0) + 1);
        setState(() {});
        return ScanFeedback('${l.item['name']}: ${l.qty.text}');
      }
    }
    try {
      final found = await widget.api.object('stock/item?code=${Uri.encodeQueryComponent(code)}&warehouseId=$_from', cache: false);
      final item = {...found, 'barcode': code};
      setState(() => _lines.add(_Line(item, 1)));
      return ScanFeedback('${item['name']}: 1');
    } on ApiException catch (e) {
      return ScanFeedback(e.message, ok: false);
    }
  }

  Future<void> _scan() async {
    await Navigator.of(context).push(MaterialPageRoute(
      builder: (_) => ScanScreen(
        title: tr('Quét hàng chuyển kho'),
        hint: tr('Mỗi lần quét cộng 1. Có thể sửa số trước khi lập phiếu.'),
        cameraBuilder: widget.cameraBuilder,
        onCode: _add,
      ),
    ));
  }

  Future<void> _submit() async {
    final lines = <Map<String, dynamic>>[];
    for (final l in _lines) {
      final q = double.tryParse(l.qty.text.trim().replaceAll(',', '.'));
      if (q == null || q <= 0) {
        setState(() => _error = '${l.item['name']}: ${tr('số lượng không hợp lệ')}');
        return;
      }
      lines.add({'itemId': l.item['id'], 'quantity': q});
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final r = await widget.api.submit('transfers', {'fromWarehouseId': _from, 'toWarehouseId': _to, 'lines': lines}, label: tr('Chuyển kho'));
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(r == null ? tr('Mất mạng: đã lưu, sẽ tự gửi khi có mạng (xem ở «Chờ gửi»).') : '${r['message'] ?? r['number']}')));
      Navigator.of(context).pop();
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  DropdownButtonFormField<int> _pick(Key key, String label, int value, void Function(int) set) => DropdownButtonFormField<int>(
        key: key,
        initialValue: value,
        isExpanded: true,
        decoration: InputDecoration(labelText: tr(label)),
        items: [for (final w in widget.warehouses) DropdownMenuItem(value: w['id'] as int, child: Text('${w['name']}'))],
        onChanged: _lines.isEmpty || label != 'Kho đi' ? (v) => setState(() => set(v!)) : null,   // đã có hàng thì không đổi kho đi (tồn đã tra theo kho đó)
      );

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Chuyển kho')),
      floatingActionButton: FloatingActionButton.extended(key: const Key('scanTransfer'), onPressed: _scan, icon: const Icon(Icons.qr_code_scanner), label: const Text('Quét mã')),
      body: ListView(padding: const EdgeInsets.fromLTRB(16, 12, 16, 96), children: [
        _pick(const Key('fromWarehouse'), 'Kho đi', _from, (v) => _from = v),
        const SizedBox(height: 8),
        _pick(const Key('toWarehouse'), 'Kho đến', _to, (v) => _to = v),
        if (_error != null) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!, style: const TextStyle(color: AppColors.danger))),
        const SizedBox(height: 8),
        if (_lines.isEmpty) const Empty('Quét mã hàng cần chuyển.', icon: Icons.qr_code_scanner),
        for (final l in _lines)
          Card(
            child: Padding(
              padding: const EdgeInsets.all(12),
              child: Row(children: [
                Expanded(
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Text('${l.item['name']}', style: const TextStyle(fontWeight: FontWeight.w600)),
                    Text('${l.item['code']} · ${tr('tồn kho đi')} ${l.item['onHand']} ${l.item['unit']}'),
                  ]),
                ),
                SizedBox(
                  width: 96,
                  child: TextField(key: Key('qty${l.item['id']}'), controller: l.qty, textAlign: TextAlign.end, keyboardType: const TextInputType.numberWithOptions(decimal: true)),
                ),
              ]),
            ),
          ),
        if (_lines.isNotEmpty) ...[
          const SizedBox(height: 8),
          FilledButton(key: const Key('submitTransfer'), onPressed: _busy || _from == _to ? null : _submit, child: const Text('Lập phiếu chuyển kho')),
          if (_from == _to) const Padding(padding: EdgeInsets.only(top: 6), child: Text('Kho đi và kho đến phải khác nhau.')),
        ],
      ]),
    );
  }
}
