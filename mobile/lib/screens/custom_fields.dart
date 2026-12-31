import 'package:material_ui/material_ui.dart' hide Text;

import '../format.dart';
import '../l10n.dart';
import '../ui_text.dart';

/// Trường tùy biến do quản trị thêm trên web (Thiết lập → Trường tùy biến). Giá trị lưu dạng chuẩn như web:
/// số "1234.5", ngày "yyyy-MM-dd", có / không "true"; để trống = không lưu. Máy chủ kiểm tra lại khi lưu.
class CustomFieldsEditor extends StatefulWidget {
  const CustomFieldsEditor({super.key, required this.defs, required this.values});
  final List<Map<String, dynamic>> defs;

  /// FieldId → giá trị; được cập nhật trực tiếp khi người dùng nhập
  final Map<int, String?> values;

  @override
  State<CustomFieldsEditor> createState() => _CustomFieldsEditorState();
}

class _CustomFieldsEditorState extends State<CustomFieldsEditor> {
  final _controllers = <int, TextEditingController>{};

  TextEditingController _text(int id) =>
      _controllers.putIfAbsent(id, () => TextEditingController(text: widget.values[id] ?? ''));

  @override
  void dispose() {
    for (final c in _controllers.values) {
      c.dispose();
    }
    super.dispose();
  }

  Widget _field(Map<String, dynamic> f) {
    final id = f['id'] as int;
    final label = '${f['label']}${f['required'] == true ? ' *' : ''}';
    final help = f['help'] as String?;
    switch (f['type'] as String) {
      case 'checkbox':
        return CheckboxListTile(
            key: Key('cf$id'),
            contentPadding: EdgeInsets.zero,
            controlAffinity: ListTileControlAffinity.leading,
            value: widget.values[id] == 'true',
            title: Text(label),
            subtitle: help == null ? null : Text(help),
            onChanged: (v) => setState(() => widget.values[id] = v == true ? 'true' : null));
      case 'select':
        final options = (f['options'] as List? ?? const []).cast<String>();
        final current = widget.values[id];
        return DropdownButtonFormField<String>(
            key: Key('cf$id'),
            initialValue: current != null && options.contains(current) ? current : null,
            decoration: InputDecoration(labelText: label, helperText: help),
            items: [
              const DropdownMenuItem(value: '', child: Text('—')),
              for (final o in options) DropdownMenuItem(value: o, child: Text(o)),
            ],
            onChanged: (v) => widget.values[id] = v == null || v.isEmpty ? null : v);
      case 'date':
        final v = widget.values[id];
        return ListTile(
            key: Key('cf$id'),
            contentPadding: EdgeInsets.zero,
            title: Text(label),
            subtitle: Text(v == null || v.isEmpty ? (help ?? tr('Chưa chọn')) : day(v)),
            trailing: Row(mainAxisSize: MainAxisSize.min, children: [
              if (v != null && v.isNotEmpty)
                IconButton(tooltip: tr('Xóa'), icon: const Icon(Icons.clear), onPressed: () => setState(() => widget.values[id] = null)),
              const Icon(Icons.calendar_today),
            ]),
            onTap: () async {
              final now = DateTime.now();
              final picked = await showDatePicker(
                  context: context,
                  initialDate: DateTime.tryParse(v ?? '') ?? now,
                  firstDate: DateTime(now.year - 20),
                  lastDate: DateTime(now.year + 20));
              if (picked != null) setState(() => widget.values[id] = picked.toIso8601String().substring(0, 10));
            });
      default:
        final type = f['type'] as String;
        return TextField(
            key: Key('cf$id'),
            controller: _text(id),
            maxLines: type == 'longtext' ? 3 : 1,
            maxLength: type == 'longtext' ? 4000 : 300,
            keyboardType: type == 'number' ? const TextInputType.numberWithOptions(decimal: true) : null,
            decoration: InputDecoration(labelText: label, helperText: help),
            onChanged: (s) {
              final t = s.trim();
              widget.values[id] = t.isEmpty ? null : (type == 'number' ? t.replaceAll(',', '.') : t);
            });
    }
  }

  @override
  Widget build(BuildContext context) {
    if (widget.defs.isEmpty) return const SizedBox.shrink();
    final theme = Theme.of(context);
    final children = <Widget>[];
    String? section = '\u0000';
    for (final f in widget.defs) {
      final s = (f['section'] as String?)?.trim();
      if (s != section) {
        section = s;
        children.add(Padding(
            padding: const EdgeInsets.only(top: 12, bottom: 4),
            child: Text(s == null || s.isEmpty ? 'Thông tin bổ sung' : s, style: theme.textTheme.titleSmall)));
      }
      children.add(_field(f));
    }
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: children);
  }
}
