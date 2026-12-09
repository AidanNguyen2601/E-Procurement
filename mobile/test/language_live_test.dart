import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart' hide Text;

import 'package:eprocurement_mobile/l10n.dart';
import 'package:eprocurement_mobile/ui_text.dart';
import 'package:eprocurement_mobile/widgets.dart';

void main() {
  tearDown(() => Lang.en = false);

  testWidgets('đổi ngôn ngữ: widget const đang hiển thị cũng đổi chữ ngay, không cần dựng lại màn hình', (tester) async {
    await tester.pumpWidget(const MaterialApp(
      home: Scaffold(body: Column(children: [SectionTitle('Giao diện'), Text('Ngôn ngữ')])),
    ));
    expect(find.text('Giao diện'), findsOneWidget);
    Lang.en = true;
    await tester.pump();
    expect(find.text('Appearance'), findsOneWidget);
    expect(find.text('Language'), findsOneWidget);
    Lang.en = false;
    await tester.pump();
    expect(find.text('Giao diện'), findsOneWidget);
  });
}
