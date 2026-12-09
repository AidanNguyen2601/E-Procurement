import '../l10n.dart';
import 'package:material_ui/material_ui.dart' hide Text;

import '../ui_text.dart';

import '../api.dart';
import '../format.dart';
import '../theme.dart';
import '../widgets.dart';

/// Ủy quyền phê duyệt khi vắng mặt: xem, lập mới, thu hồi. Quy tắc (tối đa 90 ngày, không trùng thời gian…) do máy chủ kiểm.
class DelegationScreen extends StatefulWidget {
  const DelegationScreen({super.key, required this.api});
  final Api api;

  @override
  State<DelegationScreen> createState() => _DelegationScreenState();
}

class _DelegationScreenState extends State<DelegationScreen> {
  Map<String, dynamic>? _data;
  String? _error;
  String? _notice;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final data = await widget.api.object('delegations', cache: false);
      if (mounted) setState(() => _data = data);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _revoke(int id) async {
    try {
      await widget.api.post('delegations/$id/revoke');
      if (mounted) setState(() => _notice = 'Đã thu hồi ủy quyền.');
      await _load();
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _create() async {
    final message = await showModalBottomSheet<String>(
      useSafeArea: true,
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => _NewDelegation(api: widget.api),
    );
    if (message != null && mounted) {
      setState(() => _notice = message);
      await _load();
    }
  }

  @override
  Widget build(BuildContext context) {
    final data = _data;
    final items = (data?['items'] as List?)?.cast<Map<String, dynamic>>() ?? const [];
    return Scaffold(
      appBar: AppBar(title: const Text('Ủy quyền duyệt')),
      floatingActionButton: data?['canDelegate'] == true
          ? FloatingActionButton.extended(
              key: const Key('newDelegation'),
              onPressed: _create,
              icon: const Icon(Icons.add),
              label: const Text('Ủy quyền'))
          : null,
      body: data == null
          ? (_error == null
              ? const Center(child: CircularProgressIndicator())
              : ErrorState(message: _error!, retry: _load))
          : ListView(padding: const EdgeInsets.fromLTRB(16, 12, 16, 96), children: [
              if (_notice != null)
                Padding(
                    padding: const EdgeInsets.only(bottom: 8),
                    child: Text(_notice!, style: const TextStyle(color: AppColors.success))),
              if (_error != null)
                Padding(
                    padding: const EdgeInsets.only(bottom: 8),
                    child: Text(_error!, style: const TextStyle(color: AppColors.danger))),
              if (items.isEmpty) const Empty('Chưa có ủy quyền nào.', icon: Icons.swap_horiz),
              for (final d in items)
                Card(
                  child: Padding(
                    padding: const EdgeInsets.all(14),
                    child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Row(children: [
                        Expanded(
                          child: Text(d['mine'] == true ? 'Bạn → ${d['to']}' : '${d['from']} → bạn',
                              style: const TextStyle(fontWeight: FontWeight.w600)),
                        ),
                        Pill(
                            d['revoked'] == true ? 'Đã thu hồi' : (d['active'] == true ? 'Đang hiệu lực' : 'Hết / chưa tới hạn'),
                            color: d['active'] == true && d['revoked'] != true ? AppColors.success : AppColors.muted),
                      ]),
                      const SizedBox(height: 4),
                      Text('${day(d['start'] as String?)} – ${day(d['end'] as String?)}',
                          style: TextStyle(fontSize: 12.5, color: AppColors.muted)),
                      if (d['reason'] != null) Text(d['reason'] as String),
                      if (d['mine'] == true && d['revoked'] != true && (d['active'] == true || DateTime.tryParse('${d['end']}')?.isAfter(DateTime.now()) == true))
                        Align(
                          alignment: Alignment.centerRight,
                          child: TextButton(
                              key: Key('revoke${d['id']}'),
                              onPressed: () => _revoke(d['id'] as int),
                              child: const Text('Thu hồi')),
                        ),
                    ]),
                  ),
                ),
            ]),
    );
  }
}

class _NewDelegation extends StatefulWidget {
  const _NewDelegation({required this.api});
  final Api api;

  @override
  State<_NewDelegation> createState() => _NewDelegationState();
}

class _NewDelegationState extends State<_NewDelegation> {
  List<Map<String, dynamic>>? _people;
  int? _to;
  DateTime _from = DateTime.now();
  DateTime _until = DateTime.now().add(const Duration(days: 7));
  final _reason = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    widget.api.list('delegations/candidates', cache: false).then((p) {
      if (mounted) setState(() => _people = p);
    }).catchError((Object e) {
      if (mounted) setState(() => _error = '$e');
    });
  }

  @override
  void dispose() {
    _reason.dispose();
    super.dispose();
  }

  Future<void> _pick(bool start) async {
    final picked = await showDatePicker(
        context: context,
        initialDate: start ? _from : _until,
        firstDate: DateTime.now().subtract(const Duration(days: 1)),
        lastDate: DateTime.now().add(const Duration(days: 365)));
    if (picked != null) setState(() => start ? _from = picked : _until = picked);
  }

  String _iso(DateTime d) => '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

  Future<void> _submit() async {
    if (_to == null) {
      setState(() => _error = 'Chọn người nhận ủy quyền.');
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final r = await widget.api.post('delegations',
          body: {'toUserId': _to, 'startDate': _iso(_from), 'endDate': _iso(_until), 'reason': _reason.text.trim()});
      if (mounted) Navigator.of(context).pop(r['message'] as String);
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
    final people = _people;
    return SingleChildScrollView(
      padding: EdgeInsets.fromLTRB(20, 0, 20, 20 + MediaQuery.of(context).viewInsets.bottom),
      child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        const Text('Ủy quyền phê duyệt', style: TextStyle(fontSize: 19, fontWeight: FontWeight.w700)),
        const SizedBox(height: 12),
        if (people == null && _error == null) const Center(child: CircularProgressIndicator()),
        if (people != null)
          DropdownButtonFormField<int>(
            key: const Key('delegate'),
            isExpanded: true,
            decoration: InputDecoration(labelText: tr('Người nhận ủy quyền')),
            items: [
              for (final p in people)
                DropdownMenuItem(value: p['id'] as int, child: Text('${p['name']} · ${p['department']}', overflow: TextOverflow.ellipsis)),
            ],
            onChanged: (v) => setState(() => _to = v),
          ),
        const SizedBox(height: 8),
        Row(children: [
          Expanded(
              child: OutlinedButton(
                  key: const Key('delegateFrom'), onPressed: () => _pick(true), child: Text('Từ ${day(_iso(_from))}'))),
          const SizedBox(width: 8),
          Expanded(
              child: OutlinedButton(
                  key: const Key('delegateTo'), onPressed: () => _pick(false), child: Text('Đến ${day(_iso(_until))}'))),
        ]),
        TextField(
            key: const Key('delegateReason'),
            controller: _reason,
            maxLength: 500,
            decoration: InputDecoration(labelText: tr('Lý do (ví dụ: đi công tác)'))),
        if (_error != null) Text(_error!, style: const TextStyle(color: AppColors.danger)),
        const SizedBox(height: 12),
        FilledButton(
            key: const Key('delegateSubmit'), onPressed: _busy ? null : _submit, child: Text(_busy ? 'Đang gửi…' : 'Ủy quyền')),
      ]),
    );
  }
}
