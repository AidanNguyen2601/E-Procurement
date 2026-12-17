import '../l10n.dart';
import 'package:material_ui/material_ui.dart' hide Text;

import '../ui_text.dart';

import '../api.dart';
import '../format.dart';
import '../theme.dart';
import '../widgets.dart';
import '../attachments.dart';
import '../share.dart';
import 'request_form.dart';

/// Chi tiết một hồ sơ, kèm nút duyệt khi đến lượt người dùng.
class DocumentScreen extends StatefulWidget {
  const DocumentScreen(
      {super.key,
      required this.api,
      required this.type,
      required this.id,
      required this.requireSignature,
      this.sharer = const PlatformSharer()});
  final Sharer sharer;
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
      showDragHandle: true,
      builder: (_) => DecisionSheet(
        api: widget.api,
        approve: approve,
        // mỗi chứng từ nói rõ có cần ký không (vd. chuyển ngân sách không ký)
        requireSignature: (_doc?['needsSignature'] as bool?) ?? widget.requireSignature,
        submit: (comment, password, signKey) => widget.api
            .decide(widget.type, widget.id, approve: approve, comment: comment, password: password, signKey: signKey),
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
        if (doc != null)
          IconButton(
              key: const Key('share'),
              tooltip: tr('Chia sẻ'),
              onPressed: () => widget.sharer.text(shareText(widget.api.server, widget.type, widget.id, doc),
                  subject: doc['number'] as String?),
              icon: const Icon(Icons.share_outlined)),
        if (existing != null)
          IconButton(
              key: const Key('edit'),
              tooltip: tr('Sửa'),
              onPressed: () => _edit(existing),
              icon: const Icon(Icons.edit_outlined)),
      ]),
      body: doc == null
          ? (_error == null
              ? const Center(child: CircularProgressIndicator())
              : ErrorState(message: _error!, retry: _load))
          : Column(children: [StaleBanner(api: widget.api), Expanded(child: _body(doc))]),
      bottomNavigationBar: !canDecide
          ? null
          : Container(
              decoration: BoxDecoration(
                  color: AppColors.surface, border: Border(top: BorderSide(color: AppColors.border))),
              child: SafeArea(
                child: Padding(
                  padding: const EdgeInsets.fromLTRB(16, 12, 16, 12),
                  child: Row(children: [
                    Expanded(
                      child: OutlinedButton.icon(
                        key: const Key('reject'),
                        style: OutlinedButton.styleFrom(foregroundColor: AppColors.danger),
                        onPressed: () => _decide(false),
                        icon: const Icon(Icons.close, size: 18),
                        label: Text(widget.type == 'pr' || widget.type == 'stock-request' ? 'Từ chối' : 'Trả lại'),
                      ),
                    ),
                    const SizedBox(width: 12),
                    Expanded(
                      child: FilledButton.icon(
                        key: const Key('approve'),
                        onPressed: doc?['warningBlocks'] == true ? null : () => _decide(true),
                        icon: const Icon(Icons.check, size: 18),
                        label: const Text('Duyệt'),
                      ),
                    ),
                  ]),
                ),
              ),
            ),
    );
  }

  Widget _body(Map<String, dynamic> doc) {
    final fields = (doc['fields'] as List).cast<Map<String, dynamic>>();
    final lines = (doc['lines'] as List).cast<Map<String, dynamic>>();
    final history = (doc['history'] as List).cast<Map<String, dynamic>>();
    final kind = DocumentKind.of(widget.type);
    final muted = TextStyle(fontSize: 12.5, color: AppColors.muted);

    return ListView(padding: const EdgeInsets.fromLTRB(16, 4, 16, 24), children: [
      Card(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Wrap(spacing: 6, runSpacing: 6, children: [
              Pill(kind.label, color: kind.color),
              Pill(doc['status'] as String? ?? '', color: statusColor(doc['status'] as String?)),
            ]),
            const SizedBox(height: 12),
            Text(doc['title'] as String? ?? '',
                style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w600, height: 1.35)),
            if (doc['amount'] != null) ...[
              const SizedBox(height: 8),
              Text(money(doc['amount'] as num?),
                  style: TextStyle(fontSize: 28, fontWeight: FontWeight.w700, color: AppColors.brandText)),
            ],
          ]),
        ),
      ),
      if (doc['warning'] != null)
        Container(
          margin: const EdgeInsets.only(bottom: 10),
          padding: const EdgeInsets.all(14),
          decoration: BoxDecoration(
            color: AppColors.warning.withValues(alpha: 0.1),
            borderRadius: BorderRadius.circular(14),
            border: Border.all(color: AppColors.warning.withValues(alpha: 0.35)),
          ),
          child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            const Icon(Icons.warning_amber_rounded, color: AppColors.warning),
            const SizedBox(width: 10),
            Expanded(child: Text(doc['warning'] as String)),
          ]),
        ),
      if (fields.isNotEmpty)
        Card(
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
            child: Column(children: [
              for (final (n, f) in fields.indexed) ...[
                if (n > 0) const Divider(),
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 10),
                  child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    SizedBox(width: 112, child: Text(f['label'] as String, style: muted)),
                    const SizedBox(width: 8),
                    Expanded(child: Text(f['value'] as String, style: const TextStyle(fontWeight: FontWeight.w500))),
                  ]),
                ),
              ],
            ]),
          ),
        ),
      if (doc['note'] != null)
        Padding(
          padding: const EdgeInsets.fromLTRB(4, 0, 4, 4),
          child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Icon(Icons.info_outline, size: 16, color: AppColors.muted),
            const SizedBox(width: 6),
            Expanded(child: Text(doc['note'] as String, style: muted)),
          ]),
        ),
      SectionTitle('${doc['note'] == null ? 'Hàng hóa / dịch vụ' : 'Nội dung'} (${lines.length})'),
      if (lines.isNotEmpty)
        Card(
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 4),
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              for (final (n, l) in lines.indexed) ...[
                if (n > 0) const Divider(),
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 12),
                  child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                    Text(l['description'] as String? ?? '', style: const TextStyle(fontWeight: FontWeight.w600)),
                    const SizedBox(height: 2),
                    // đề nghị / đơn hàng gửi số lượng và đơn giá; hồ sơ khác gửi sẵn dòng mô tả
                    Text(
                        l['detail'] as String? ??
                            '${quantity(l['quantity'] as num?)} ${l['unit'] ?? ''} × ${money(l['price'] as num?)}',
                        style: muted),
                    if (l['amount'] != null)
                      Text(money(l['amount'] as num?),
                          textAlign: TextAlign.right,
                          style: TextStyle(fontWeight: FontWeight.w700, color: AppColors.brandText)),
                  ]),
                ),
              ],
            ]),
          ),
        ),
      AttachmentsSection(api: widget.api, type: widget.type, id: widget.id),
      if (history.isNotEmpty) const SectionTitle('Lịch sử xử lý'),
      for (final (n, h) in history.indexed)
        Padding(
          padding: const EdgeInsets.only(left: 4, bottom: 14),
          child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Container(
              margin: const EdgeInsets.only(top: 5, right: 12),
              width: 10,
              height: 10,
              decoration: BoxDecoration(
                  shape: BoxShape.circle, color: n == history.length - 1 ? AppColors.brand : AppColors.border),
            ),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text('${h['action']}', style: const TextStyle(fontWeight: FontWeight.w500)),
                Text('${h['who'] ?? ''} · ${dayTime(h['date'] as String?)}', style: muted),
                if (h['comment'] != null) Text(h['comment'] as String, style: const TextStyle(fontSize: 13)),
              ]),
            ),
          ]),
        ),
    ]);
  }
}

/// Nhập ý kiến và ký xác nhận (vân tay / khuôn mặt nếu đã bật, không thì mật khẩu).
/// Lỗi (sai mật khẩu, thiếu lý do…) hiện ngay tại đây để sửa.
class DecisionSheet extends StatefulWidget {
  const DecisionSheet(
      {super.key,
      required this.api,
      required this.approve,
      required this.requireSignature,
      required this.submit,
      this.title,
      this.requireComment});
  final Api api;
  final bool approve;
  final bool requireSignature;
  final String? title;

  /// Mặc định: từ chối thì bắt buộc có lý do.
  final bool? requireComment;
  final Future<String> Function(String comment, String password, String? signKey) submit;

  @override
  State<DecisionSheet> createState() => _DecisionSheetState();
}

class _DecisionSheetState extends State<DecisionSheet> {
  final _comment = TextEditingController();
  final _password = TextEditingController();
  bool _busy = false;
  bool _bio = false; // ký bằng vân tay / khuôn mặt
  String? _error;

  @override
  void initState() {
    super.initState();
    _checkBiometric();
  }

  Future<void> _checkBiometric() async {
    if (!widget.requireSignature) return;
    final usable = await widget.api.hasSigningKey() && await widget.api.biometrics.available();
    if (usable && mounted) setState(() => _bio = true);
  }

  @override
  void dispose() {
    _comment.dispose();
    _password.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_busy) return;
    if ((widget.requireComment ?? !widget.approve) && _comment.text.trim().isEmpty) {
      setState(() => _error = 'Nhập lý do.');
      return;
    }
    if (widget.requireSignature && !_bio && _password.text.isEmpty) {
      setState(() => _error = 'Nhập mật khẩu để ký xác nhận.');
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      String? key;
      if (widget.requireSignature && _bio) {
        key = await widget.api.unlockSigningKey(widget.approve ? 'Xác nhận ký duyệt' : 'Xác nhận ký quyết định');
        if (key == null) {
          if (mounted) {
            setState(() {
              _error = 'Chưa xác nhận được vân tay / khuôn mặt.';
              _busy = false;
            });
          }
          return;
        }
      }
      final message = await widget.submit(_comment.text.trim(), _password.text, key);
      if (mounted) Navigator.of(context).pop(message);
    } on ApiException catch (e) {
      // khóa ký hết hiệu lực (phiên bị thu hồi…): bỏ khóa, quay lại nhập mật khẩu
      if (_bio && e.message.contains('Khóa ký')) {
        await widget.api.dropSigningKey();
        _bio = false;
      }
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
    final color = widget.approve ? AppColors.success : AppColors.danger;
    // cuộn được để không tràn khi bàn phím mở trên máy nhỏ
    return SingleChildScrollView(
      padding: EdgeInsets.fromLTRB(20, 0, 20, 20 + MediaQuery.of(context).viewInsets.bottom),
      child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Row(children: [
          IconBubble(widget.approve ? Icons.verified_outlined : Icons.undo, color: color),
          const SizedBox(width: 12),
          Expanded(
            child: Text(widget.title ?? (widget.approve ? 'Duyệt chứng từ' : 'Không duyệt'),
                style: const TextStyle(fontSize: 19, fontWeight: FontWeight.w700)),
          ),
        ]),
        const SizedBox(height: 16),
        TextField(
          key: const Key('comment'),
          controller: _comment,
          maxLength: 500,
          maxLines: 2,
          decoration: InputDecoration(
              labelText: (widget.requireComment ?? !widget.approve) ? 'Lý do' : 'Ý kiến (tùy chọn)'),
        ),
        if (widget.requireSignature && !_bio)
          TextField(
            key: const Key('signPassword'),
            controller: _password,
            obscureText: true,
            decoration: InputDecoration(labelText: tr('Mật khẩu để ký'), prefixIcon: const Icon(Icons.lock_outline)),
          ),
        if (_error != null)
          Padding(
            padding: const EdgeInsets.only(top: 8),
            child: Text(_error!, style: const TextStyle(color: AppColors.danger)),
          ),
        const SizedBox(height: 16),
        FilledButton.icon(
          key: const Key('confirm'),
          style: FilledButton.styleFrom(backgroundColor: widget.approve ? null : AppColors.danger),
          onPressed: _busy ? null : _submit,
          icon: Icon(widget.requireSignature && _bio ? Icons.fingerprint : Icons.check, size: 20),
          label: Text(_busy ? 'Đang gửi…' : (widget.requireSignature && _bio ? 'Ký bằng vân tay / khuôn mặt' : 'Xác nhận')),
        ),
        if (widget.requireSignature && _bio)
          TextButton(
              key: const Key('usePassword'),
              onPressed: _busy ? null : () => setState(() => _bio = false),
              child: const Text('Dùng mật khẩu')),
      ]),
    );
  }
}
