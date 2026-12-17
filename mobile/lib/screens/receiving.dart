import 'package:material_ui/material_ui.dart' hide Text;

import '../api.dart';
import '../format.dart';
import '../gs1.dart';
import '../l10n.dart';
import '../photos.dart';
import '../scanner.dart';
import '../theme.dart';
import '../ui_text.dart';
import '../widgets.dart';

String _plain(double v) => v == v.roundToDouble() ? v.round().toString() : v.toString();
double _parse(String text) => double.tryParse(text.trim().replaceAll(',', '.')) ?? 0;
String _iso(DateTime d) => '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// Danh sách đơn hàng đang chờ nhận; quét mã QR trên đơn (hoặc mã vạch hàng, nếu chỉ một đơn đang chờ mặt hàng đó) để mở thẳng đơn.
class ReceivingListScreen extends StatefulWidget {
  const ReceivingListScreen({super.key, required this.api, this.cameraBuilder, this.photoSource = pickPhoto});
  final Api api;
  final PhotoSource photoSource;

  /// Chỉ dùng khi kiểm thử (thay camera thật)
  final CameraBuilder? cameraBuilder;

  @override
  State<ReceivingListScreen> createState() => _ReceivingListScreenState();
}

class _ReceivingListScreenState extends State<ReceivingListScreen> {
  final TextEditingController _search = TextEditingController();
  Map<String, dynamic>? _data;
  String? _error;
  String? _notice;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final q = _search.text.trim();
      final data = await widget.api.object('receiving/orders${q.isEmpty ? '' : '?q=${Uri.encodeQueryComponent(q)}'}', cache: false);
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

  Future<void> _open(int orderId, {String? scanned}) async {
    final done = await Navigator.of(context).push<String>(MaterialPageRoute(
        builder: (_) => ReceivingOrderScreen(api: widget.api, orderId: orderId, initialCode: scanned, cameraBuilder: widget.cameraBuilder, photoSource: widget.photoSource)));
    if (done != null && mounted) setState(() => _notice = done);
    await _load();
  }

  Future<void> _scan() async {
    int? orderId;
    String? itemCode;
    await Navigator.of(context).push(MaterialPageRoute(
      builder: (_) => ScanScreen(
        title: tr('Quét mã đơn / hàng'),
        hint: tr('Quét mã QR in trên đơn đặt hàng, hoặc mã vạch của hàng để mở đơn đang chờ mặt hàng đó.'),
        cameraBuilder: widget.cameraBuilder,
        onCode: (code) async {
          try {
            final r = await widget.api.object('receiving/lookup?code=${Uri.encodeQueryComponent(code)}', cache: false);
            if (r['kind'] == 'order') {
              orderId = r['orderId'] as int;
              return ScanFeedback('${r['number']}', close: true);
            }
            final lines = (r['lines'] as List).cast<Map<String, dynamic>>();
            final orders = {for (final l in lines) l['orderId'] as int: l['orderNumber']};
            if (orders.isEmpty) return ScanFeedback(tr('Không có đơn nào đang chờ nhận mặt hàng này.'), ok: false);
            if (orders.length > 1) {
              return ScanFeedback('${tr('Mặt hàng có ở nhiều đơn')} (${orders.values.join(', ')}). ${tr('Quét mã QR của đơn trước.')}', ok: false);
            }
            orderId = orders.keys.first;
            itemCode = code;
            return ScanFeedback('${r['name']}', close: true);
          } on ApiException catch (e) {
            return ScanFeedback(e.message, ok: false);
          }
        },
      ),
    ));
    if (orderId != null && mounted) await _open(orderId!, scanned: itemCode);
  }

  @override
  Widget build(BuildContext context) {
    final data = _data;
    final items = (data?['items'] as List?)?.cast<Map<String, dynamic>>() ?? const [];
    return Scaffold(
      appBar: AppBar(title: const Text('Nhận hàng')),
      floatingActionButton: data?['canReceive'] == true
          ? FloatingActionButton.extended(key: const Key('scanOrder'), onPressed: _scan, icon: const Icon(Icons.qr_code_scanner), label: const Text('Quét mã'))
          : null,
      body: data == null
          ? (_error == null ? const Center(child: CircularProgressIndicator()) : ErrorState(message: _error!, retry: _load))
          : data['canReceive'] != true
              ? const Empty('Tài khoản này không lập phiếu nhận hàng.', icon: Icons.lock_outline)
              : RefreshIndicator(
                  onRefresh: _load,
                  child: ListView(padding: const EdgeInsets.fromLTRB(16, 12, 16, 96), children: [
                    TextField(
                      key: const Key('receivingSearch'),
                      controller: _search,
                      textInputAction: TextInputAction.search,
                      onSubmitted: (_) => _load(),
                      decoration: InputDecoration(prefixIcon: const Icon(Icons.search), hintText: tr('Số đơn hoặc nhà cung cấp')),
                    ),
                    if (_notice != null)
                      Padding(padding: const EdgeInsets.only(top: 10), child: Text(_notice!, style: const TextStyle(color: AppColors.success))),
                    if (_error != null)
                      Padding(padding: const EdgeInsets.only(top: 10), child: Text(_error!, style: const TextStyle(color: AppColors.danger))),
                    const SizedBox(height: 8),
                    if (items.isEmpty) const Empty('Không có đơn nào đang chờ nhận hàng.', icon: Icons.local_shipping_outlined),
                    for (final o in items)
                      Card(
                        child: InkWell(
                          key: Key('order${o['id']}'),
                          borderRadius: BorderRadius.circular(16),
                          onTap: () => _open(o['id'] as int),
                          child: Padding(
                            padding: const EdgeInsets.all(14),
                            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                              Row(children: [
                                Expanded(child: Text('${o['number']}', style: const TextStyle(fontWeight: FontWeight.w700))),
                                if (o['late'] == true) const Pill('Trễ hạn giao', color: AppColors.danger),
                              ]),
                              Text('${o['vendor']}'),
                              const SizedBox(height: 4),
                              Text('${tr('Hạn giao')}: ${day(o['deliveryDate'] as String?)} · ${o['open']}/${o['lines']} ${tr('dòng còn thiếu')}',
                                  style: TextStyle(fontSize: 12.5, color: AppColors.muted)),
                            ]),
                          ),
                        ),
                      ),
                  ]),
                ),
    );
  }
}

class _LineState {
  _LineState(this.json)
      : id = json['id'] as int,
        remaining = (json['remaining'] as num).toDouble();
  final Map<String, dynamic> json;
  final int id;
  final double remaining;
  final TextEditingController accepted = TextEditingController();
  final TextEditingController rejected = TextEditingController();
  final TextEditingController lot = TextEditingController();
  final TextEditingController serials = TextEditingController();
  final TextEditingController note = TextEditingController();
  DateTime? expiry;

  String get description => '${json['description']}';
  String? get barcode => json['barcode'] as String?;
  String? get itemCode => json['itemCode'] as String?;
  double get acceptedQty => _parse(accepted.text);
  double get rejectedQty => _parse(rejected.text);
  bool get touched => acceptedQty > 0 || rejectedQty > 0;
  bool get tooMany => acceptedQty > remaining + 1e-9;

  bool matches(String code) => codeMatches(code, barcode: barcode, itemCode: itemCode);

  void dispose() {
    for (final c in [accepted, rejected, lot, serials, note]) {
      c.dispose();
    }
  }
}

/// Nhận hàng của một đơn: quét mã vạch từng sản phẩm để cộng số nhận (mỗi lần quét +1), chỉnh tay khi cần, rồi lập phiếu nhận.
class ReceivingOrderScreen extends StatefulWidget {
  const ReceivingOrderScreen({super.key, required this.api, required this.orderId, this.initialCode, this.cameraBuilder, this.photoSource = pickPhoto});
  final PhotoSource photoSource;
  final Api api;
  final int orderId;
  final String? initialCode;
  final CameraBuilder? cameraBuilder;

  @override
  State<ReceivingOrderScreen> createState() => _ReceivingOrderScreenState();
}

class _ReceivingOrderScreenState extends State<ReceivingOrderScreen> {
  Map<String, dynamic>? _order;
  List<_LineState> _lines = [];
  final TextEditingController _deliveryNote = TextEditingController();
  final TextEditingController _note = TextEditingController();
  String? _error;
  String? _flash;
  bool _busy = false;
  int? _warehouse;
  final List<PickedPhoto> _photos = [];
  static const int _maxPhotos = 6;

  Future<void> _addPhoto(PhotoOrigin origin) async {
    if (_photos.length >= _maxPhotos) return;
    try {
      final p = await widget.photoSource(origin);
      if (p != null && mounted) setState(() => _photos.add(p));
    } catch (_) {
      // máy không mở được camera / thư viện ảnh (chưa cấp quyền…)
      if (mounted) setState(() => _error = tr('Không mở được camera hoặc thư viện ảnh. Kiểm tra quyền của ứng dụng.'));
    }
  }

  /// Gửi các ảnh lên phiếu vừa lập; trả về số ảnh đã gửi được
  Future<int> _uploadPhotos(String number) async {
    var sent = 0;
    for (final p in _photos) {
      try {
        await widget.api.upload('receiving/receipts/${Uri.encodeComponent(number)}/photos', p.name.isEmpty ? 'anh.jpg' : p.name, p.bytes);
        sent++;
      } on ApiException {
        // ảnh này không gửi được: các ảnh còn lại vẫn thử, người dùng được báo số ảnh thiếu
      }
    }
    return sent;
  }

  Widget _photoSection() => Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        SectionTitle(tr('Ảnh hàng nhận (tùy chọn)')),
        Wrap(spacing: 8, runSpacing: 8, children: [
          for (var i = 0; i < _photos.length; i++)
            Stack(key: Key('photo$i'), children: [
              ClipRRect(borderRadius: BorderRadius.circular(8), child: Image.memory(_photos[i].bytes, width: 72, height: 72, fit: BoxFit.cover, errorBuilder: (_, __, ___) => const SizedBox(width: 72, height: 72, child: Icon(Icons.image)))),
              Positioned(
                  right: 0,
                  top: 0,
                  child: InkWell(key: Key('removePhoto$i'), onTap: () => setState(() => _photos.removeAt(i)), child: const CircleAvatar(radius: 11, backgroundColor: Colors.black54, child: Icon(Icons.close, size: 14, color: Colors.white)))),
            ]),
          if (_photos.length < _maxPhotos) ...[
            OutlinedButton.icon(key: const Key('addPhotoCamera'), onPressed: _busy ? null : () => _addPhoto(PhotoOrigin.camera), icon: const Icon(Icons.photo_camera_outlined), label: Text(tr('Chụp ảnh'))),
            OutlinedButton.icon(key: const Key('addPhotoGallery'), onPressed: _busy ? null : () => _addPhoto(PhotoOrigin.gallery), icon: const Icon(Icons.photo_library_outlined), label: Text(tr('Chọn ảnh'))),
          ],
        ]),
      ]);

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _deliveryNote.dispose();
    _note.dispose();
    for (final l in _lines) {
      l.dispose();
    }
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final o = await widget.api.object('receiving/orders/${widget.orderId}', cache: false);
      if (!mounted) return;
      setState(() {
        _order = o;
        _lines = [for (final l in (o['lines'] as List).cast<Map<String, dynamic>>()) _LineState(l)];
        final whs = ((o['warehouses'] as List?) ?? const []).cast<Map<String, dynamic>>();
        _warehouse = whs.length > 1 ? ((o['warehouseId'] as int?) ?? (whs.firstWhere((w) => w['isDefault'] == true, orElse: () => whs.first)['id'] as int)) : null;
      });
      final code = widget.initialCode;
      if (code != null) {
        final r = _apply(code);
        if (r != null) setState(() => _flash = r.message);
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  /// Cộng 1 cho dòng khớp mã; null nếu không dòng nào khớp.
  ScanFeedback? _apply(String code) {
    final line = _lines.where((l) => l.matches(code)).fold<_LineState?>(null, (best, l) {
      // nhiều dòng cùng mặt hàng: ưu tiên dòng còn chỗ
      if (best == null) return l;
      return best.acceptedQty >= best.remaining && l.acceptedQty < l.remaining ? l : best;
    });
    if (line == null) return null;
    // mã GS1 có số lô / hạn dùng: điền vào dòng; một dòng phiếu nhận chỉ ghi được một lô
    final g = Gs1.parse(code);
    if (g?.lot != null && line.lot.text.trim().isNotEmpty && line.lot.text.trim().toUpperCase() != g!.lot!.toUpperCase()) {
      return ScanFeedback('"${line.description}": ${tr('lô khác lô đã ghi trên dòng')} (${line.lot.text.trim()}). ${tr('Lập phiếu nhận riêng cho lô này.')}', ok: false);
    }
    if (line.acceptedQty + 1 > line.remaining + 1e-9) {
      return ScanFeedback('"${line.description}": ${tr('đã đủ số lượng còn lại')} (${quantity(line.remaining)})', ok: false);
    }
    final next = line.acceptedQty + 1;
    setState(() {
      line.accepted.text = _plain(next);
      if (g?.lot != null && line.lot.text.trim().isEmpty) line.lot.text = g!.lot!;
      if (g?.expiry != null && line.expiry == null) line.expiry = g!.expiry;
    });
    return ScanFeedback('+1 ${line.description} → ${quantity(next)}/${quantity(line.remaining)}');
  }

  Future<ScanFeedback> _onScan(String code) async {
    final order = _order!;
    if (code.toUpperCase().startsWith('EPROC:PO:')) {
      return ScanFeedback(
          code.substring(9).trim() == '${order['number']}' ? tr('Đây là mã QR của đơn này – hãy quét mã vạch hàng.') : tr('Đây là mã của đơn khác.'),
          ok: false);
    }
    final hit = _apply(code);
    if (hit != null) return hit;
    try {
      final r = await widget.api.object('receiving/lookup?code=${Uri.encodeQueryComponent(code)}&orderId=${widget.orderId}', cache: false);
      return ScanFeedback('"${r['name']}": ${tr('không có trong đơn này hoặc đã nhận đủ.')}', ok: false);
    } on ApiException catch (e) {
      return ScanFeedback(e.message, ok: false);
    }
  }

  Future<void> _scan() async {
    await Navigator.of(context).push(MaterialPageRoute(
      builder: (_) => ScanScreen(
        title: tr('Quét hàng nhận'),
        hint: tr('Quét mã vạch từng sản phẩm: mỗi lần quét cộng 1 vào số nhận.'),
        cameraBuilder: widget.cameraBuilder,
        onCode: _onScan,
      ),
    ));
    if (mounted) setState(() => _flash = null);
  }

  List<_LineState> get _picked => _lines.where((l) => l.touched).toList();
  bool get _valid => _picked.isNotEmpty && !_picked.any((l) => l.tooMany);

  Future<void> _submit() async {
    final picked = _picked;
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text('${tr('Lập phiếu nhận')} (${picked.length} ${tr('dòng')})'),
        content: SingleChildScrollView(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
            for (final l in picked)
              Padding(
                padding: const EdgeInsets.only(bottom: 6),
                child: Text('• ${l.description}: ${quantity(l.acceptedQty)}${l.rejectedQty > 0 ? ' (${tr('không đạt')} ${quantity(l.rejectedQty)})' : ''}'),
              ),
          ]),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Kiểm tra lại')),
          FilledButton(key: const Key('confirmReceive'), onPressed: () => Navigator.pop(ctx, true), child: const Text('Xác nhận nhận hàng')),
        ],
      ),
    );
    if (ok != true || !mounted) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final res = await widget.api.submit('receiving/orders/${widget.orderId}', label: '${tr('Nhận hàng')} ${_order?['number'] ?? ''}', {
        'deliveryNoteNo': _deliveryNote.text.trim(),
        'note': _note.text.trim(),
        if (_warehouse != null) 'warehouseId': _warehouse,
        'lines': [
          for (final l in picked)
            {
              'lineId': l.id,
              'accepted': l.acceptedQty,
              'rejected': l.rejectedQty,
              'lotNo': l.lot.text.trim(),
              'expiryDate': l.expiry == null ? null : _iso(l.expiry!),
              'serials': l.serials.text,
              'note': l.note.text.trim(),
            }
        ],
      });
      if (!mounted) return;
      if (res == null) {
        Navigator.of(context).pop(tr('Mất mạng: đã lưu, sẽ tự gửi khi có mạng (xem ở «Chờ gửi»).') + (_photos.isEmpty ? '' : ' ${tr('Ảnh chưa gửi: đính kèm lại ở đơn hàng trên web khi có mạng.')}'));
        return;
      }
      final info = res['info'] as String?;
      var photoNote = '';
      if (_photos.isNotEmpty) {
        final sent = await _uploadPhotos('${res['number']}');
        photoNote = sent == _photos.length
            ? ' ${tr('Đã đính kèm')} $sent ${tr('ảnh')}.'
            : ' ${_photos.length - sent} ${tr('ảnh chưa gửi được: đính kèm lại ở đơn hàng trên web.')}';
      }
      if (!mounted) return;
      Navigator.of(context).pop('${res['message']}${info == null ? '' : ' $info'}$photoNote');
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Widget _lineCard(_LineState l) {
    final received = (l.json['received'] as num).toDouble();
    final ordered = (l.json['ordered'] as num).toDouble();
    final unit = '${l.json['unit'] ?? ''}';
    final done = l.remaining <= 0;
    return Card(
      key: Key('line${l.id}'),
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Text(l.description, style: const TextStyle(fontWeight: FontWeight.w700)),
          if (l.itemCode != null)
            Text('${l.itemCode}${l.barcode == null ? '' : ' · ▮ ${l.barcode}'}', style: TextStyle(fontSize: 12, color: AppColors.muted)),
          const SizedBox(height: 4),
          Text('${tr('Đặt')} ${quantity(ordered)} · ${tr('đã nhận')} ${quantity(received)} · ${tr('còn')} ${quantity(l.remaining)} $unit',
              style: TextStyle(fontSize: 12.5, color: AppColors.muted)),
          const SizedBox(height: 8),
          Wrap(crossAxisAlignment: WrapCrossAlignment.center, spacing: 6, runSpacing: 4, children: [
            IconButton.outlined(
              key: Key('minus${l.id}'),
              onPressed: l.acceptedQty > 0 ? () => setState(() => l.accepted.text = l.acceptedQty - 1 <= 0 ? '' : _plain(l.acceptedQty - 1)) : null,
              icon: const Icon(Icons.remove),
            ),
            SizedBox(
              width: 84,
              child: TextField(
                key: Key('accepted${l.id}'),
                controller: l.accepted,
                enabled: !done,
                textAlign: TextAlign.center,
                keyboardType: const TextInputType.numberWithOptions(decimal: true),
                onChanged: (_) => setState(() {}),
                decoration: InputDecoration(hintText: '0', errorText: l.tooMany ? tr('Quá số còn lại') : null),
              ),
            ),
            IconButton.outlined(
              key: Key('plus${l.id}'),
              onPressed: done ? null : () => setState(() => l.accepted.text = _plain(l.acceptedQty + 1)),
              icon: const Icon(Icons.add),
            ),
            const SizedBox(width: 6),
            if (!done) TextButton(key: Key('all${l.id}'), onPressed: () => setState(() => l.accepted.text = _plain(l.remaining)), child: const Text('Nhận hết')),
          ]),
          Theme(
            data: Theme.of(context).copyWith(dividerColor: Colors.transparent),
            child: ExpansionTile(
              tilePadding: EdgeInsets.zero,
              title: Text(tr('Chi tiết: không đạt, số lô, hạn dùng, serial'), style: const TextStyle(fontSize: 13.5)),
              children: [
                TextField(
                    key: Key('rejected${l.id}'),
                    controller: l.rejected,
                    keyboardType: const TextInputType.numberWithOptions(decimal: true),
                    onChanged: (_) => setState(() {}),
                    decoration: InputDecoration(labelText: tr('Số lượng không đạt (trả NCC)'))),
                const SizedBox(height: 8),
                TextField(controller: l.lot, decoration: InputDecoration(labelText: tr('Số lô'))),
                const SizedBox(height: 8),
                Align(
                  alignment: Alignment.centerLeft,
                  child: OutlinedButton.icon(
                    onPressed: () async {
                      final d = await showDatePicker(
                          context: context, initialDate: l.expiry ?? DateTime.now().add(const Duration(days: 365)), firstDate: DateTime.now(), lastDate: DateTime(2100));
                      if (d != null) setState(() => l.expiry = d);
                    },
                    icon: const Icon(Icons.event),
                    label: Text(l.expiry == null ? tr('Hạn dùng') : '${tr('Hạn dùng')}: ${day(l.expiry!.toIso8601String())}'),
                  ),
                ),
                const SizedBox(height: 8),
                TextField(controller: l.serials, maxLines: 3, decoration: InputDecoration(labelText: tr('Số serial (mỗi dòng một số)'))),
                const SizedBox(height: 8),
                TextField(controller: l.note, decoration: InputDecoration(labelText: tr('Ghi chú dòng'))),
              ],
            ),
          ),
        ]),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final o = _order;
    return Scaffold(
      appBar: AppBar(
        title: Text(o == null ? 'Nhận hàng' : '${o['number']}'),
        actions: [if (o != null) IconButton(key: const Key('scanLines'), tooltip: tr('Quét hàng'), onPressed: _scan, icon: const Icon(Icons.qr_code_scanner))],
      ),
      bottomNavigationBar: o == null
          ? null
          : SafeArea(
              child: Padding(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
                child: FilledButton.icon(
                  key: const Key('submitReceipt'),
                  onPressed: _valid && !_busy ? _submit : null,
                  icon: _busy ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2)) : const Icon(Icons.inventory_2_outlined),
                  label: Text(_picked.isEmpty ? tr('Nhập hoặc quét số lượng nhận') : '${tr('Lập phiếu nhận')} (${_picked.length} ${tr('dòng')})'),
                ),
              ),
            ),
      body: o == null
          ? (_error == null ? const Center(child: CircularProgressIndicator()) : ErrorState(message: _error!, retry: _load))
          : ListView(padding: const EdgeInsets.fromLTRB(16, 12, 16, 24), children: [
              Card(
                child: Padding(
                  padding: const EdgeInsets.all(14),
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Text('${o['vendor']}', style: const TextStyle(fontWeight: FontWeight.w700)),
                    Text('${tr('Hạn giao')}: ${day(o['deliveryDate'] as String?)}${o['address'] == null ? '' : ' · ${o['address']}'}',
                        style: TextStyle(fontSize: 12.5, color: AppColors.muted)),
                    const SizedBox(height: 10),
                    TextField(key: const Key('deliveryNote'), controller: _deliveryNote, decoration: InputDecoration(labelText: tr('Số phiếu giao hàng của NCC'))),
                    if (_warehouse != null) ...[
                      const SizedBox(height: 10),
                      DropdownButtonFormField<int>(
                        key: const Key('warehouse'),
                        initialValue: _warehouse,
                        isExpanded: true,
                        decoration: InputDecoration(labelText: tr('Kho nhập')),
                        items: [for (final w in (o['warehouses'] as List).cast<Map<String, dynamic>>()) DropdownMenuItem<int>(value: w['id'] as int, child: Text('${w['name']}', overflow: TextOverflow.ellipsis))],
                        onChanged: _busy ? null : (v) => setState(() => _warehouse = v),
                      ),
                    ],
                  ]),
                ),
              ),
              if (_flash != null)
                Padding(padding: const EdgeInsets.only(top: 8), child: Text(_flash!, style: const TextStyle(color: AppColors.success, fontWeight: FontWeight.w600))),
              if (_error != null)
                Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!, key: const Key('receiveError'), style: const TextStyle(color: AppColors.danger))),
              const SectionTitle('Hàng cần nhận'),
              for (final l in _lines) _lineCard(l),
              const SizedBox(height: 4),
              TextField(controller: _note, maxLines: 2, decoration: InputDecoration(labelText: tr('Ghi chú phiếu nhận'))),
              const SizedBox(height: 4),
              _photoSection(),
            ]),
    );
  }
}
