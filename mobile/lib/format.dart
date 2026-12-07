/// Định dạng số, tiền, ngày theo kiểu Việt Nam.
String money(num? value) {
  if (value == null) return '';
  final digits = value.round().abs().toString();
  final grouped = digits.replaceAllMapped(RegExp(r'\B(?=(\d{3})+(?!\d))'), (_) => '.');
  return '${value < 0 ? '-' : ''}$grouped đ';
}

String quantity(num? value) {
  if (value == null) return '';
  final text = value == value.roundToDouble() ? value.round().toString() : value.toString();
  return text.replaceAll('.', ',');
}

String day(String? iso) {
  final d = DateTime.tryParse(iso ?? '');
  return d == null ? '' : '${_two(d.day)}/${_two(d.month)}/${d.year}';
}

String dayTime(String? iso) {
  final d = DateTime.tryParse(iso ?? '');
  return d == null ? '' : '${day(iso)} ${_two(d.hour)}:${_two(d.minute)}';
}

String _two(int n) => n.toString().padLeft(2, '0');
