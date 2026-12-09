/// Phiên bản của ứng dụng này; giữ khớp với `version:` trong pubspec.yaml.
const appVersion = '0.2.0';

/// a < b theo số phiên bản kiểu 1.2.3 (phần thiếu tính là 0, phần không phải số tính là 0).
bool versionLess(String a, String b) {
  List<int> parse(String v) => v.split('+').first.split('.').map((p) => int.tryParse(p) ?? 0).toList();
  final x = parse(a), y = parse(b);
  for (var i = 0; i < 3; i++) {
    final p = i < x.length ? x[i] : 0, q = i < y.length ? y[i] : 0;
    if (p != q) return p < q;
  }
  return false;
}

/// Kết quả hỏi máy chủ về phiên bản.
class VersionStatus {
  const VersionStatus({this.min, this.latest, this.url});
  final String? min;
  final String? latest;
  final String? url;

  /// Phiên bản này quá cũ, máy chủ không còn chấp nhận.
  bool get mustUpdate => min != null && versionLess(appVersion, min!);

  /// Có bản mới hơn nhưng chưa bắt buộc.
  bool get canUpdate => latest != null && versionLess(appVersion, latest!);
}
