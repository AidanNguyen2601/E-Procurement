import 'package:material_ui/material_ui.dart' as m;

import 'l10n.dart';

/// `Text` của ứng dụng: dịch nội dung theo ngôn ngữ đang chọn rồi hiển thị.
/// Mọi màn hình dùng widget này thay cho `Text` của framework nên chữ cố định lẫn thông báo lỗi đều đổi theo ngôn ngữ.
/// Tự lắng nghe [Lang.changes] để widget `const` cũng đổi chữ ngay khi chọn ngôn ngữ khác.
class Text extends m.StatelessWidget {
  const Text(this.data,
      {super.key, this.style, this.textAlign, this.maxLines, this.overflow, this.softWrap, this.textScaler});

  final String data;
  final m.TextStyle? style;
  final m.TextAlign? textAlign;
  final int? maxLines;
  final m.TextOverflow? overflow;
  final bool? softWrap;
  final m.TextScaler? textScaler;

  @override
  m.Widget build(m.BuildContext context) => m.ValueListenableBuilder<bool>(
        valueListenable: Lang.changes,
        builder: (_, __, ___) => m.Text(tr(data),
            style: style, textAlign: textAlign, maxLines: maxLines, overflow: overflow, softWrap: softWrap, textScaler: textScaler),
      );
}
