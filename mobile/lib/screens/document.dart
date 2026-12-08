import 'package:material_ui/material_ui.dart';

import '../api.dart';
import '../format.dart';
import '../widgets.dart';
import 'request_form.dart';

/// Chi tiết đề nghị mua hàng / đơn mua hàng, kèm nút duyệt khi đến lượt người dùng.
class DocumentScreen extends StatefulWidget {
  const DocumentScreen(
      {super.key, required this.api, required this.type, required this.id, required this.requireSignature});
  final Api api;
  final String type;
  final int id;
  final bool requireSignature;

  @override
  State<DocumentScreen> createState() => _DocumentScreenState();
}

class _DocumentScreenState extends State<DocumentScreen> {
  Map<String, dynamic>? _doc;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _error = null);
    try {
      final doc = await widget.api.object(Api.documentPath(widget.type, widget.id));
      if (mounted) setState(() => _doc = doc);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _decide(bool approve) async {
    final message = await showModalBottomSheet<String>(
      useSafeArea: true,
      context: context,
      isScrollControlled: true,
      builder: (_) => DecisionSheet(
        approve: approve,
        requireSignature: widget.requireSignature,
        submit: (comment, password) =>
            widget.api.decide(widget.type, widget.id, approve: approve, comment: comment, password: password),
      ),
    );
    if (message == null || !mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message)));
    Navigator.of(context).pop(true);
  }

  Future<void> _edit(Map<String, dynamic> existing) async {
    final saved = await Navigator.of(context).push<bool>(
        MaterialPageRoute(builder: (_) => RequestFormScreen(api: widget.api, id: widget.id, existing: existing)));
    if (saved == true && mounted) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) {
    final doc = _doc;
    final canDecide = doc?['canDecide'] == true;
    final existing = doc?['edit'] as Map<String, dynamic>?;
    return Scaffold(
      appBar: AppBar(title: Text(doc?['number'] as String? ?? 'Chứng từ'), actions: [
        if (existing != null)
          IconButton(
              key: const Key('edit'), tooltip: 'Sửa', onPressed: () => _edit(existing), icon: const Icon(Icons.edit)),
      ]),
      body: doc == null
          ? Center(
              child: _error == null
                  ? const CircularProgressIndicator()
                  : Column(mainAxisSize: MainAxisSize.min, children: [
                      Padding(padding: const EdgeInsets.all(16), child: Text(_error!, textAlign: TextAlign.center)),
                      FilledButton(onPressed: _load, child: const Text('Thử lại')),
                    ]),
            )
          : _body(context, doc),
      bottomNavigationBar: !canDecide
          ? null
          : SafeArea(
              child: Padding(
                padding: const EdgeInsets.all(12),
                child: Row(children: [
                  Expanded(
                    child: OutlinedButton(
                      key: const Key('reject'),
                      onPressed: () => _decide(false),
                      child: Text(widget.type == 'pr' ? 'Từ chối' : 'Trả lại'),
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: FilledButton(
                      key: const Key('approve'),
                      onPressed: doc?['warningBlocks'] == true ? null : () => _decide(true),
                      child: const Text('Duyệt'),
                    ),
                  ),
                ]),
              ),
            ),
    );
  }

  Widget _body(BuildContext context, Map<String, dynamic> doc) {
    final theme = Theme.of(context);
    final fields = (doc['fields'] as List).cast<Map<String, dynamic>>();
    final lines = (doc['lines'] as List).cast<Map<String, dynamic>>();
    final history = (doc['history'] as List).cast<Map<String, dynamic>>();
    return ListView(padding: const EdgeInsets.all(12), children: [
      Text(doc['title'] as String? ?? '', style: theme.textTheme.titleLarge),
      const SizedBox(height: 4),
      if (doc['amount'] != null) Text(money(doc['amount'] as num?), style: theme.textTheme.headlineSmall),
      Text(doc['status'] as String? ?? ''),
      if (doc['warning'] != null)
        Card(
          color: theme.colorScheme.errorContainer,
          child: Padding(
            padding: const EdgeInsets.all(12),
            child: Text(doc['warning'] as String, style: TextStyle(color: theme.colorScheme.onErrorContainer)),
          ),
        ),
      const SizedBox(height: 8),
      for (final f in fields)
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 3),
          child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            SizedBox(width: 120, child: Text(f['label'] as String, style: theme.textTheme.bodySmall)),
            Expanded(child: Text(f['value'] as String)),
          ]),
        ),
      if (doc['note'] != null)
        Padding(
            padding: const EdgeInsets.only(top: 8),
            child: Text(doc['note'] as String, style: theme.textTheme.bodySmall)),
      SectionTitle('${doc['note'] == null ? 'Hàng hóa / dịch vụ' : 'Nội dung'} (${lines.length})'),
      for (final l in lines)
        Card(
          child: ListTile(
            title: Text(l['description'] as String? ?? ''),
            // đề nghị / đơn hàng gửi số lượng và đơn giá; hồ sơ khác gửi sẵn dòng mô tả
            subtitle: Text([
              l['detail'] as String? ??
                  '${quantity(l['quantity'] as num?)} ${l['unit'] ?? ''} × ${money(l['price'] as num?)}',
              if (l['amount'] != null) '= ${money(l['amount'] as num?)}',
            ].join('\n')),
          ),
        ),
      if (history.isNotEmpty) const SectionTitle('Lịch sử xử lý'),
      for (final h in history)
        ListTile(
          dense: true,
          title: Text('${h['action']} – ${h['who'] ?? ''}'),
          subtitle: Text([dayTime(h['date'] as String?), h['comment']].whereType<String>().join('\n')),
        ),
    ]);
  }
}

/// Nhập ý kiến và mật khẩu ký. Lỗi (sai mật khẩu, thiếu lý do…) hiện ngay tại đây để sửa.
class DecisionSheet extends StatefulWidget {
  const DecisionSheet({super.key, required this.approve, required this.requireSignature, required this.submit});
  final bool approve;
  final bool requireSignature;
  final Future<String> Function(String comment, String password) submit;

  @override
  State<DecisionSheet> createState() => _DecisionSheetState();
}

class _DecisionSheetState extends State<DecisionSheet> {
  final _comment = TextEditingController();
  final _password = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _comment.dispose();
    _password.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_busy) return;
    if (!widget.approve && _comment.text.trim().isEmpty) {
      setState(() => _error = 'Nhập lý do.');
      return;
    }
    if (widget.requireSignature && _password.text.isEmpty) {
      setState(() => _error = 'Nhập mật khẩu để ký xác nhận.');
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final message = await widget.submit(_comment.text.trim(), _password.text);
      if (mounted) Navigator.of(context).pop(message);
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          _error = e.message;
          _busy = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.fromLTRB(16, 16, 16, 16 + MediaQuery.of(context).viewInsets.bottom),
      child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text(widget.approve ? 'Duyệt chứng từ' : 'Không duyệt', style: Theme.of(context).textTheme.titleLarge),
        const SizedBox(height: 12),
        TextField(
          key: const Key('comment'),
          controller: _comment,
          maxLength: 500,
          maxLines: 2,
          decoration: InputDecoration(
              labelText: widget.approve ? 'Ý kiến (tùy chọn)' : 'Lý do', border: const OutlineInputBorder()),
        ),
        if (widget.requireSignature)
          TextField(
            key: const Key('signPassword'),
            controller: _password,
            obscureText: true,
            decoration: const InputDecoration(labelText: 'Mật khẩu để ký', border: OutlineInputBorder()),
          ),
        if (_error != null)
          Padding(
            padding: const EdgeInsets.only(top: 8),
            child: Text(_error!, style: TextStyle(color: Theme.of(context).colorScheme.error)),
          ),
        const SizedBox(height: 12),
        FilledButton(
          key: const Key('confirm'),
          onPressed: _busy ? null : _submit,
          child: Text(_busy ? 'Đang gửi…' : 'Xác nhận'),
        ),
      ]),
    );
  }
}
