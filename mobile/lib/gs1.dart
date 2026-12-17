/// Đọc mã GS1 (GS1-128 / GS1 DataMatrix): GTIN (01), số lô (10), hạn dùng (17), serial (21).
/// Nhận dạng máy quét trả về (mục độ dài thay đổi ngăn bằng ký tự GS) và dạng in có ngoặc «(01)…(10)…». Mã thường trả về null.
class Gs1 {
  const Gs1({this.gtin, this.lot, this.expiry, this.serial});
  final String? gtin;
  final String? lot;
  final DateTime? expiry;
  final String? serial;

  static const _gs = '\u001d';
  static const _fixed = {'00': 18, '01': 14, '02': 14, '11': 6, '12': 6, '13': 6, '15': 6, '16': 6, '17': 6, '20': 2};
  static const _variable = {'10', '21', '22', '30', '37', '240', '241', '250', '251', '400'};

  static Gs1? parse(String raw) {
    var s = raw.trim();
    for (final p in [']C1', ']d2', ']Q3', ']e0']) {
      if (s.startsWith(p)) {
        s = s.substring(p.length);
        break;
      }
    }
    final ai = <String, String>{};
    if (s.startsWith('(')) {
      for (final m in RegExp(r'\((\d{2,4})\)([^(]*)').allMatches(s)) {
        ai[m.group(1)!] = m.group(2)!.trim();
      }
    } else {
      if (!(s.startsWith('01') && s.length >= 16) && !(s.startsWith('00') && s.length >= 20)) return null;
      var i = 0;
      while (i < s.length) {
        if (s[i] == _gs) {
          i++;
          continue;
        }
        final key = i + 2 <= s.length ? s.substring(i, i + 2) : '';
        final len = _fixed[key];
        if (len != null) {
          if (i + 2 + len > s.length) return null;
          ai[key] = s.substring(i + 2, i + 2 + len);
          i += 2 + len;
          continue;
        }
        final key3 = i + 3 <= s.length ? s.substring(i, i + 3) : '';
        final k = _variable.contains(key) ? key : (_variable.contains(key3) ? key3 : null);
        if (k == null) break;
        var end = s.indexOf(_gs, i + k.length);
        if (end < 0) end = s.length;
        ai[k] = s.substring(i + k.length, end);
        i = end;
      }
    }
    if (!ai.containsKey('01') && !ai.containsKey('10') && !ai.containsKey('17')) return null;
    String? clean(String? v) => v == null || v.trim().isEmpty ? null : v.trim();
    return Gs1(gtin: ai['01'], lot: clean(ai['10']), expiry: date(ai['17']), serial: clean(ai['21']));
  }

  /// YYMMDD; DD = 00 là ngày cuối tháng
  static DateTime? date(String? v) {
    if (v == null || v.length != 6 || int.tryParse(v) == null) return null;
    final y = 2000 + int.parse(v.substring(0, 2)), m = int.parse(v.substring(2, 4)), d = int.parse(v.substring(4));
    if (m < 1 || m > 12) return null;
    final last = DateTime(y, m + 1, 0).day;
    if (d > last) return null;
    return DateTime(y, m, d == 0 ? last : d);
  }
}

/// Mã quét khớp mã vạch / mã hàng của mặt hàng: mã GS1 so theo GTIN (bỏ số 0 đầu, GTIN-14 ↔ EAN-13)
bool codeMatches(String scanned, {String? barcode, String? itemCode}) {
  final g = Gs1.parse(scanned);
  String norm(String s) => s.trim().toLowerCase().replaceFirst(RegExp(r'^0+'), '');
  if (g?.gtin != null) return barcode != null && norm(barcode) == norm(g!.gtin!);
  final c = scanned.trim().toLowerCase();
  return (barcode != null && barcode.toLowerCase() == c) || (itemCode != null && itemCode.toLowerCase() == c);
}
