import 'dart:convert';

import 'package:material_ui/material_ui.dart' hide Text;

import '../api.dart';
import '../format.dart';
import '../gs1.dart';
import '../l10n.dart';
import '../scanner.dart';
import '../theme.dart';
import '../ui_text.dart';
import '../widgets.dart';
import 'transfer.dart';

String _plain(double v) => v == v.roundToDouble() ? v.round().toString() : v.toString();

/// Danh sách đợt kiểm kê đang mở; mở đợt mới cho một kho.
class StocktakeListScreen extends StatefulWidget {
  const StocktakeListScreen({super.key, required this.api, this.cameraBuilder});
  final Api api;

  /// Chỉ dùng khi kiểm thử (thay camera thật)
  final CameraBuilder? cameraBuilder;

  @override
  State<StocktakeListScreen> createState() => _StocktakeListScreenState();
}

class _StocktakeListScreenState extends State<StocktakeListScreen> {
  Map<String, dynamic>? _data;
  String? _error;
  int? _warehouse;
  bool _includeZero = false;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final data = await widget.api.object('stocktakes', cache: false);
      if (mounted) {
        setState(() {
          _data = data;
          _error = null;
        });
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _openCount(int id) async {
    await Navigator.of(context).push(MaterialPageRoute(builder: (_) => StocktakeCountScreen(api: widget.api, id: id, cameraBuilder: widget.cameraBuilder)));
    await _load();
  }

  Future<void> _create(int warehouseId) async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final r = await widget.api.post('stocktakes', body: {'warehouseId': warehouseId, 'includeZero': _includeZero}) as Map<String, dynamic>;
      if (mounted) await _openCount(r['id'] as int);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final data = _data;
    final items = (data?['items'] as List?)?.cast<Map<String, dynamic>>() ?? const [];
    final warehouses = (data?['warehouses'] as List?)?.cast<Map<String, dynamic>>() ?? const [];
    final chosen = _warehouse ?? (warehouses.isEmpty ? null : warehouses.first['id'] as int);
    return Scaffold(
      appBar: AppBar(title: const Text('Kiểm kê kho'), actions: [
        if (data?['canCount'] == true && warehouses.length > 1)
          IconButton(
            key: const Key('openTransfer'),
            tooltip: tr('Chuyển kho'),
            icon: const Icon(Icons.swap_horiz),
            onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => TransferScreen(api: widget.api, warehouses: warehouses, cameraBuilder: widget.cameraBuilder))),
          ),
      ]),
      body: data == null
          ? (_error == null ? const Center(child: CircularProgressIndicator()) : ErrorState(message: _error!, retry: _load))
          : data['canCount'] != true
              ? const Empty('Tài khoản này không kiểm kê kho.', icon: Icons.lock_outline)
              : RefreshIndicator(
                  onRefresh: _load,
                  child: ListView(padding: const EdgeInsets.fromLTRB(16, 12, 16, 24), children: [
                    if (_error != null)
                      Padding(padding: const EdgeInsets.only(bottom: 10), child: Text(_error!, style: const TextStyle(color: AppColors.danger))),
                    for (final s in items)
                      Card(
                        child: ListTile(
                          key: Key('stocktake${s['id']}'),
                          title: Text('${s['number']} – ${s['warehouse']}'),
                          subtitle: Text('${tr('${s['status']}')} · ${tr('đã đếm')} ${s['counted']}/${s['lines']}'),
                          trailing: s['counting'] == true ? const Icon(Icons.chevron_right) : null,
                          onTap: s['counting'] == true ? () => _openCount(s['id'] as int) : null,
                        ),
                      ),
                    if (items.isEmpty) const Empty('Không có đợt kiểm kê nào đang mở.', icon: Icons.inventory_2_outlined),
                    const SizedBox(height: 16),
                    const SectionTitle('Mở đợt kiểm kê mới'),
                    DropdownButtonFormField<int>(
                      key: const Key('stocktakeWarehouse'),
                      initialValue: chosen,
                      isExpanded: true,
                      items: [for (final w in warehouses) DropdownMenuItem(value: w['id'] as int, child: Text('${w['name']}'))],
                      onChanged: (v) => setState(() => _warehouse = v),
                    ),
                    CheckboxListTile(
                      contentPadding: EdgeInsets.zero,
                      controlAffinity: ListTileControlAffinity.leading,
                      title: const Text('Gồm cả hàng tồn bằng 0'),
                      value: _includeZero,
                      onChanged: (v) => setState(() => _includeZero = v ?? false),
                    ),
                    FilledButton(key: const Key('openStocktake'), onPressed: _busy || chosen == null ? null : () => _create(chosen), child: const Text('Mở đợt kiểm kê')),
                  ]),
                ),
    );
  }
}

/// Đếm một đợt: quét mã vạch (mỗi lần cộng 1) hoặc nhập số; không hiện tồn hệ thống.
class StocktakeCountScreen extends StatefulWidget {
  const StocktakeCountScreen({super.key, required this.api, required this.id, this.cameraBuilder});
  final Api api;
  final int id;
  final CameraBuilder? cameraBuilder;

  @override
  State<StocktakeCountScreen> createState() => _StocktakeCountScreenState();
}

class _StocktakeCountScreenState extends State<StocktakeCountScreen> {
  Map<String, dynamic>? _data;
  final Map<int, TextEditingController> _counts = {};
  String? _error;
  String? _notice;
  bool _restored = false;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    for (final c in _counts.values) {
      c.dispose();
    }
    super.dispose();
  }

  String get _draftKey => 'stocktakeDraft:${widget.id}';

  /// Lưu số đang gõ trên máy sau mỗi thay đổi, để thoát màn hình hay mất mạng giữa chừng không mất số đếm
  Future<void> _saveDraft() async {
    if (_data?['counting'] != true) return;
    await widget.api.store.write(_draftKey, jsonEncode({for (final e in _counts.entries) '${e.key}': e.value.text}));
  }

  List<Map<String, dynamic>> get _lines => (_data?['lines'] as List?)?.cast<Map<String, dynamic>>() ?? const [];

  /// Nạp lại danh sách nhưng giữ số đang gõ dở
  Future<void> _load() async {
    try {
      final data = await widget.api.object('stocktakes/${widget.id}', cache: false);
      if (!mounted) return;
      for (final l in (data['lines'] as List).cast<Map<String, dynamic>>()) {
        final counted = (l['counted'] as num?)?.toDouble();
        _counts.putIfAbsent(l['id'] as int, () => TextEditingController(text: counted == null ? '' : _plain(counted))..addListener(_saveDraft));
      }
      final draft = _restored ? null : await widget.api.store.read(_draftKey);
      _restored = true;
      if (draft != null && data['counting'] == true) {
        var changed = false;
        (jsonDecode(draft) as Map<String, dynamic>).forEach((k, v) {
          final c = _counts[int.tryParse(k)];
          if (c != null && c.text != v) {
            c.text = v as String;
            changed = true;
          }
        });
        if (changed) _notice = tr('Đã khôi phục số đếm chưa lưu từ lần trước.');
      }
      setState(() {
        _data = data;
        _error = null;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  static double? _number(String text) => double.tryParse(text.trim().replaceAll(',', '.'));

  /// Dòng của mặt hàng được quét; mã GS1 có số lô thì chọn đúng dòng lô đó (null nếu lô chưa có trong đợt)
  Map<String, dynamic>? _match(String code) {
    final hits = _lines.where((l) => codeMatches(code, barcode: l['barcode'] as String?, itemCode: l['itemCode'] as String?)).toList();
    if (hits.isEmpty) return null;
    final g = Gs1.parse(code);
    if (g?.lot == null) return hits.first;
    for (final l in hits) {
      if ((l['lotNo'] as String?)?.toUpperCase() == g!.lot!.toUpperCase()) return l;
    }
    return null;
  }

  Future<void> _scan() async {
    await Navigator.of(context).push(MaterialPageRoute(
      builder: (_) => ScanScreen(
        title: tr('Quét hàng đang đếm'),
        hint: tr('Mỗi lần quét cộng 1 vào số đếm. Hàng ngoài danh sách được thêm vào đợt.'),
        cameraBuilder: widget.cameraBuilder,
        onCode: (raw) async {
          final code = raw.trim();
          var line = _match(code);
          if (line == null) {
            try {
              final g = Gs1.parse(code);
              await widget.api.post('stocktakes/${widget.id}/lines', body: {'code': code, if (g?.lot != null) 'lotNo': g!.lot, if (g?.expiry != null) 'lotExpiry': g!.expiry!.toIso8601String()});
            } on ApiException catch (e) {
              return ScanFeedback(e.message, ok: false);
            }
            await _load();
            line = _match(code);
            if (line == null) return ScanFeedback(tr('Không tìm thấy mặt hàng có mã này.'), ok: false);
          }
          final c = _counts[line['id'] as int]!;
          c.text = _plain((_number(c.text) ?? 0) + 1);
          return ScanFeedback('${line['name']}: ${c.text}');
        },
      ),
    ));
    if (mounted) setState(() {});
  }

  Future<void> _save(bool submit) async {
    final counts = <Map<String, dynamic>>[];
    for (final l in _lines) {
      final text = _counts[l['id'] as int]!.text.trim();
      final value = _number(text);
      if (text.isNotEmpty && (value == null || value < 0)) {
        setState(() => _error = '${l['name']}: ${tr('số đếm không hợp lệ')}');
        return;
      }
      counts.add({'lineId': l['id'], 'counted': value, 'note': l['note']});
    }
    if (submit) {
      final yes = await showDialog<bool>(
        context: context,
        builder: (context) => AlertDialog(
          title: const Text('Gửi kết quả kiểm kê?'),
          content: const Text('Hàng chưa đếm sẽ không được điều chỉnh.'),
          actions: [
            TextButton(onPressed: () => Navigator.of(context).pop(false), child: const Text('Hủy')),
            FilledButton(key: const Key('confirmSubmit'), onPressed: () => Navigator.of(context).pop(true), child: const Text('Gửi duyệt')),
          ],
        ),
      );
      if (yes != true || !mounted) return;
    }
    setState(() {
      _busy = true;
      _error = null;
      _notice = null;
    });
    try {
      final r = await widget.api.submit('stocktakes/${widget.id}/count', {'counts': counts, 'submit': submit},
          label: '${tr(submit ? 'Gửi kết quả kiểm kê' : 'Lưu số đếm')} ${_data?['number'] ?? ''}');
      await widget.api.store.write(_draftKey, null);
      if (!mounted) return;
      if (r == null) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(tr('Mất mạng: đã lưu, sẽ tự gửi khi có mạng (xem ở «Chờ gửi»).'))));
        if (submit) Navigator.of(context).pop();
        return;
      }
      if (submit) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text('${r['message']}')));
        Navigator.of(context).pop();
        return;
      }
      setState(() => _notice = '${r['message']}');
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final data = _data;
    final counting = data?['counting'] == true;
    return Scaffold(
      appBar: AppBar(title: Text(data == null ? 'Kiểm kê kho' : '${data['number']}')),
      floatingActionButton: counting ? FloatingActionButton.extended(key: const Key('scanCount'), onPressed: _scan, icon: const Icon(Icons.qr_code_scanner), label: const Text('Quét mã')) : null,
      body: data == null
          ? (_error == null ? const Center(child: CircularProgressIndicator()) : ErrorState(message: _error!, retry: _load))
          : ListView(padding: const EdgeInsets.fromLTRB(16, 12, 16, 96), children: [
              Text('${data['warehouse']} · ${tr('${data['status']}')}'),
              if (_notice != null) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_notice!, style: const TextStyle(color: AppColors.success))),
              if (_error != null) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!, style: const TextStyle(color: AppColors.danger))),
              const SizedBox(height: 8),
              for (final l in _lines)
                Card(
                  child: Padding(
                    padding: const EdgeInsets.all(12),
                    child: Row(children: [
                      Expanded(
                        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                          Text('${l['name']}', style: const TextStyle(fontWeight: FontWeight.w600)),
                          Text('${l['itemCode']} · ${l['unit']}${l['lotNo'] != null || l['lotExpiry'] != null ? ' · ${tr('Lô')} ${l['lotNo'] ?? ''} ${day(l['lotExpiry'] as String?)}' : ''}'),
                        ]),
                      ),
                      const SizedBox(width: 8),
                      SizedBox(
                        width: 96,
                        child: TextField(
                          key: Key('count${l['id']}'),
                          controller: _counts[l['id'] as int],
                          enabled: counting,
                          textAlign: TextAlign.end,
                          keyboardType: const TextInputType.numberWithOptions(decimal: true),
                          decoration: InputDecoration(hintText: tr('Đếm')),
                        ),
                      ),
                    ]),
                  ),
                ),
              if (counting) ...[
                const SizedBox(height: 8),
                OutlinedButton(key: const Key('saveCount'), onPressed: _busy ? null : () => _save(false), child: const Text('Lưu số đếm')),
                const SizedBox(height: 8),
                FilledButton(key: const Key('submitCount'), onPressed: _busy ? null : () => _save(true), child: const Text('Hoàn tất và gửi duyệt')),
              ],
            ]),
    );
  }
}
