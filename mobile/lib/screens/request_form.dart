import '../l10n.dart';
import 'package:material_ui/material_ui.dart' hide Text;

import '../ui_text.dart';

import '../api.dart';
import '../format.dart';
import 'custom_fields.dart';

const priorities = {1: 'Bình thường', 2: 'Khẩn', 3: 'Rất khẩn'};

/// Một dòng đang nhập. Giá là đồng (bỏ dấu chấm ngăn nghìn); số lượng cho phép phần lẻ.
class LineDraft {
  LineDraft({this.itemId, String description = '', String unit = '', num quantity = 1, num price = 0})
      : description = TextEditingController(text: description),
        unit = TextEditingController(text: unit),
        quantity = TextEditingController(text: formatQuantity(quantity)),
        price = TextEditingController(text: price == 0 ? '' : price.round().toString());

  final int? itemId;
  final TextEditingController description, unit, quantity, price;

  num get quantityValue => num.tryParse(quantity.text.trim().replaceAll(',', '.')) ?? 0;
  num get priceValue => int.tryParse(price.text.replaceAll(RegExp(r'[^0-9]'), '')) ?? 0;

  Map<String, dynamic> toJson() => {
        'itemId': itemId,
        'description': description.text.trim(),
        'unit': unit.text.trim(),
        'quantity': quantityValue,
        'price': priceValue,
      };

  void dispose() {
    description.dispose();
    unit.dispose();
    quantity.dispose();
    price.dispose();
  }
}

String formatQuantity(num value) => quantity(value);

/// Lập đề nghị mới, hoặc sửa bản nháp / bị từ chối. Đóng với true khi đã lưu.
class RequestFormScreen extends StatefulWidget {
  const RequestFormScreen({super.key, required this.api, this.id = 0, this.existing});
  final Api api;
  final int id;
  final Map<String, dynamic>? existing;

  @override
  State<RequestFormScreen> createState() => _RequestFormScreenState();
}

class _RequestFormScreenState extends State<RequestFormScreen> {
  late final _title = TextEditingController(text: widget.existing?['title'] as String? ?? '');
  late final _purpose = TextEditingController(text: widget.existing?['purpose'] as String? ?? '');
  late DateTime _needed = DateTime.tryParse(widget.existing?['neededDate'] as String? ?? '') ??
      DateTime.now().add(const Duration(days: 14));
  late int _priority = widget.existing?['priority'] as int? ?? 1;
  late final List<LineDraft> _lines = [
    for (final l in (widget.existing?['lines'] as List? ?? const []).cast<Map<String, dynamic>>())
      LineDraft(
          itemId: l['itemId'] as int?,
          description: l['description'] as String? ?? '',
          unit: l['unit'] as String? ?? '',
          quantity: l['quantity'] as num? ?? 1,
          price: l['price'] as num? ?? 0),
  ];
  bool _busy = false;
  String? _error;
  int _savedId = 0;
  // trường tùy biến: null = chưa tải được (không gửi, máy chủ giữ giá trị cũ)
  List<Map<String, dynamic>>? _customDefs;
  late final Map<int, String?> _custom = {
    for (final e in ((widget.existing?['custom'] as Map?) ?? const {}).entries) int.parse(e.key as String): e.value as String?
  };

  @override
  void initState() {
    super.initState();
    _loadCustomFields();
  }

  Future<void> _loadCustomFields() async {
    try {
      final defs = await widget.api.list('custom-fields/purchase-request');
      if (mounted) setState(() => _customDefs = defs);
    } catch (_) {
      // máy chủ cũ / mất mạng / dữ liệu lạ: form vẫn dùng được, không gửi trường tùy biến
    }
  }

  @override
  void dispose() {
    _title.dispose();
    _purpose.dispose();
    for (final l in _lines) {
      l.dispose();
    }
    super.dispose();
  }

  num get _total => _lines.fold<num>(0, (sum, l) => sum + l.quantityValue * l.priceValue);

  Future<void> _pickDate() async {
    final today = DateTime.now();
    final picked = await showDatePicker(
        context: context,
        initialDate: _needed.isBefore(today) ? today : _needed,
        firstDate: today,
        lastDate: today.add(const Duration(days: 730)));
    if (picked != null) setState(() => _needed = picked);
  }

  Future<void> _addFromCatalog() async {
    final item = await showModalBottomSheet<Map<String, dynamic>>(
        useSafeArea: true,
        context: context,
        isScrollControlled: true,
        builder: (_) => ItemSearchSheet(api: widget.api));
    if (item == null) return;
    setState(() => _lines.add(LineDraft(
        itemId: item['id'] as int,
        description: item['name'] as String,
        unit: item['unit'] as String? ?? '',
        price: item['price'] as num? ?? 0)));
  }

  Future<void> _save(bool submit) async {
    if (_busy) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final result = await widget.api.saveRequest({
        'id': _savedId != 0 ? _savedId : widget.id,
        'title': _title.text.trim(),
        'neededDate': _needed.toIso8601String().substring(0, 10),
        'priority': _priority,
        'purpose': _purpose.text.trim(),
        'lines': [for (final l in _lines) l.toJson()],
        'submit': submit,
        if (_customDefs != null) 'customFields': {for (final f in _customDefs!) '${f['id']}': _custom[f['id'] as int]},
      });
      if (!mounted) return;
      // vượt ngân sách: đã lưu nháp nhưng chưa gửi – ở lại và báo lý do; lần lưu sau sửa đúng bản đó
      if (submit && result['submitted'] != true) {
        setState(() {
          _savedId = result['id'] as int;
          _error = result['message'] as String;
          _busy = false;
        });
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(result['message'] as String)));
      Navigator.of(context).pop(true);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _error = e.message;
        _busy = false;
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(widget.id == 0 ? 'Đề nghị mua hàng mới' : 'Sửa đề nghị')),
      body: ListView(padding: const EdgeInsets.all(12), children: [
        TextField(
            key: const Key('prTitle'),
            controller: _title,
            maxLength: 200,
            decoration: InputDecoration(labelText: tr('Nội dung đề nghị'))),
        ListTile(
          contentPadding: EdgeInsets.zero,
          title: const Text('Ngày cần hàng'),
          subtitle: Text(day(_needed.toIso8601String())),
          trailing: const Icon(Icons.calendar_today),
          onTap: _pickDate,
        ),
        DropdownButtonFormField<int>(
          initialValue: _priority,
          decoration: InputDecoration(labelText: tr('Mức độ')),
          items: [for (final p in priorities.entries) DropdownMenuItem(value: p.key, child: Text(p.value))],
          onChanged: (v) => _priority = v ?? 1,
        ),
        const SizedBox(height: 12),
        TextField(
            controller: _purpose,
            maxLines: 2,
            maxLength: 1000,
            decoration: InputDecoration(labelText: tr('Mục đích sử dụng'))),
        if (_customDefs != null) CustomFieldsEditor(defs: _customDefs!, values: _custom),
        for (var i = 0; i < _lines.length; i++) _lineCard(i, _lines[i]),
        Wrap(spacing: 8, children: [
          OutlinedButton.icon(
              key: const Key('addFromCatalog'),
              onPressed: _addFromCatalog,
              icon: const Icon(Icons.search),
              label: const Text('Thêm từ danh mục')),
          TextButton.icon(
              key: const Key('addLine'),
              onPressed: () => setState(() => _lines.add(LineDraft())),
              icon: const Icon(Icons.add),
              label: const Text('Dòng tự nhập')),
        ]),
        Padding(
            padding: const EdgeInsets.symmetric(vertical: 8),
            child: Text('Tổng dự toán: ${money(_total)}', style: theme.textTheme.titleMedium)),
      ]),
      bottomNavigationBar: SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(12),
          // lỗi nằm ngay trên nút bấm để luôn nhìn thấy
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            if (_error != null)
              Padding(
                  padding: const EdgeInsets.only(bottom: 8),
                  child: Text(_error!,
                      maxLines: 4, overflow: TextOverflow.ellipsis, style: TextStyle(color: theme.colorScheme.error))),
            Row(children: [
              Expanded(
                  child: OutlinedButton(
                      key: const Key('saveDraft'),
                      onPressed: _busy ? null : () => _save(false),
                      child: const Text('Lưu nháp'))),
              const SizedBox(width: 12),
              Expanded(
                  child: FilledButton(
                      key: const Key('submitRequest'),
                      onPressed: _busy ? null : () => _save(true),
                      child: const Text('Gửi duyệt'))),
            ]),
          ]),
        ),
      ),
    );
  }

  Widget _lineCard(int index, LineDraft line) {
    InputDecoration dec(String label) => InputDecoration(labelText: label, isDense: true);
    return Card(
      key: ObjectKey(line),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(children: [
          Row(children: [
            Expanded(
                child: TextField(
                    key: Key('lineName$index'), controller: line.description, decoration: dec('Hàng hóa / dịch vụ'))),
            IconButton(
                tooltip: tr('Xóa dòng'),
                onPressed: () {
                  setState(() => _lines.remove(line));
                  // hủy sau khi ô nhập đã rời khỏi màn hình
                  WidgetsBinding.instance.addPostFrameCallback((_) => line.dispose());
                },
                icon: const Icon(Icons.delete_outline)),
          ]),
          Row(children: [
            Expanded(
                child: TextField(
                    key: Key('lineQuantity$index'),
                    controller: line.quantity,
                    keyboardType: const TextInputType.numberWithOptions(decimal: true),
                    onChanged: (_) => setState(() {}),
                    decoration: dec('Số lượng'))),
            const SizedBox(width: 8),
            Expanded(child: TextField(controller: line.unit, decoration: dec('ĐVT'))),
          ]),
          TextField(
              key: Key('linePrice$index'),
              controller: line.price,
              keyboardType: TextInputType.number,
              onChanged: (_) => setState(() {}),
              decoration: dec('Đơn giá dự kiến (đ)')),
          Align(alignment: Alignment.centerRight, child: Text('= ${money(line.quantityValue * line.priceValue)}')),
        ]),
      ),
    );
  }
}

class ItemSearchSheet extends StatefulWidget {
  const ItemSearchSheet({super.key, required this.api});
  final Api api;

  @override
  State<ItemSearchSheet> createState() => _ItemSearchSheetState();
}

class _ItemSearchSheetState extends State<ItemSearchSheet> {
  List<Map<String, dynamic>> _items = const [];
  String? _error;
  int _ticket = 0;

  @override
  void initState() {
    super.initState();
    _search('');
  }

  Future<void> _search(String text) async {
    final ticket = ++_ticket;
    try {
      final items = await widget.api.list('items?q=${Uri.encodeQueryComponent(text)}');
      // kết quả cũ về muộn thì bỏ
      if (mounted && ticket == _ticket) {
        setState(() {
          _items = items;
          _error = null;
        });
      }
    } on ApiException catch (e) {
      if (mounted && ticket == _ticket) setState(() => _error = e.message);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.of(context).viewInsets.bottom),
      child: SizedBox(
        // co theo phần màn hình còn lại khi bàn phím mở
        height: (MediaQuery.of(context).size.height - MediaQuery.of(context).viewInsets.bottom) * 0.75,
        child: Column(children: [
          Padding(
              padding: const EdgeInsets.all(12),
              child: TextField(
                  key: const Key('itemSearch'),
                  autofocus: true,
                  onChanged: _search,
                  decoration:
                      InputDecoration(labelText: tr('Tìm theo mã hoặc tên'), prefixIcon: const Icon(Icons.search)))),
          if (_error != null) Text(_error!),
          Expanded(
            child: ListView(children: [
              for (final i in _items)
                ListTile(
                  title: Text(i['name'] as String),
                  subtitle: Text('${i['code']} · ${i['unit'] ?? ''} · ${money(i['price'] as num?)}'),
                  onTap: () => Navigator.of(context).pop(i),
                ),
            ]),
          ),
        ]),
      ),
    );
  }
}
