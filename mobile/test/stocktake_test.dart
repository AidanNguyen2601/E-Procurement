import 'dart:convert';

import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/scanner.dart';
import 'package:eprocurement_mobile/screens/stocktake.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';

http.Response json(Object body, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': 'application/json'});

void main() {
  void Function(String)? scan;
  Widget fakeCamera(BuildContext c, void Function(String) onCode, TorchControl t) {
    scan = onCode;
    return const SizedBox.expand();
  }

  Future<(Api, List<Map<String, dynamic>>)> setup() async {
    final posts = <Map<String, dynamic>>[];
    final store = MemorySessionStore();
    await store.write('token', 't');
    final api = Api(
        store: store,
        client: MockClient((req) async {
          final path = req.url.path.replaceFirst('/api/mobile/', '');
          if (req.method == 'POST') {
            posts.add({'path': path, ...jsonDecode(req.body) as Map<String, dynamic>});
            return json({'message': 'Đã lưu số đếm.'});
          }
          return json({
            'id': 3,
            'number': 'KK-3',
            'warehouse': 'Kho chính',
            'status': 'Đang đếm',
            'counting': true,
            'lines': [
              {'id': 30, 'itemCode': 'VT01', 'barcode': '8934', 'name': 'Giấy A4', 'unit': 'Ram', 'counted': null, 'note': null},
              {'id': 31, 'itemCode': 'VT02', 'barcode': null, 'name': 'Bút bi', 'unit': 'Hộp', 'counted': 4.0, 'note': 'kệ 2'},
            ]
          });
        }));
    await api.restore();
    return (api, posts);
  }

  testWidgets('quét mã cộng số đếm; lưu gửi đúng số, dòng chưa đếm để trống, không hiện tồn hệ thống', (tester) async {
    final (api, posts) = await setup();
    await tester.pumpWidget(MaterialApp(home: StocktakeCountScreen(api: api, id: 3, cameraBuilder: fakeCamera)));
    await tester.pumpAndSettle();
    expect(find.text('Giấy A4'), findsOneWidget);
    expect(tester.widget<TextField>(find.byKey(const Key('count30'))).controller!.text, '');
    expect(tester.widget<TextField>(find.byKey(const Key('count31'))).controller!.text, '4');

    await tester.tap(find.byKey(const Key('scanCount')));
    await tester.pumpAndSettle();
    scan!('8934');
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('scanDone')));
    await tester.pumpAndSettle();
    expect(tester.widget<TextField>(find.byKey(const Key('count30'))).controller!.text, '1');

    await tester.tap(find.byKey(const Key('saveCount')));
    await tester.pumpAndSettle();
    expect(posts.single['path'], 'stocktakes/3/count');
    expect(posts.single['submit'], false);
    expect(posts.single['counts'], [
      {'lineId': 30, 'counted': 1.0, 'note': null},
      {'lineId': 31, 'counted': 4.0, 'note': 'kệ 2'},
    ]);
  });

  testWidgets('số gõ dở được giữ trên máy và khôi phục khi mở lại; lưu xong thì xóa nháp', (tester) async {
    final (api, posts) = await setup();
    await tester.pumpWidget(MaterialApp(home: StocktakeCountScreen(api: api, id: 3)));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('count30')), '7');
    await tester.pumpAndSettle();
    expect(await api.store.read('stocktakeDraft:3'), contains('"30":"7"'));

    await tester.pumpWidget(const SizedBox());
    await tester.pumpWidget(MaterialApp(home: StocktakeCountScreen(api: api, id: 3)));
    await tester.pumpAndSettle();
    expect(tester.widget<TextField>(find.byKey(const Key('count30'))).controller!.text, '7');
    expect(find.text('Đã khôi phục số đếm chưa lưu từ lần trước.'), findsOneWidget);

    await tester.tap(find.byKey(const Key('saveCount')));
    await tester.pumpAndSettle();
    expect(posts.single['counts'][0]['counted'], 7.0);
    expect(await api.store.read('stocktakeDraft:3'), isNull);
  });

  testWidgets('gửi duyệt phải xác nhận', (tester) async {
    final (api, posts) = await setup();
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: Builder(builder: (context) => TextButton(
        onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => StocktakeCountScreen(api: api, id: 3))),
        child: const Text('mở'))))));
    await tester.tap(find.text('mở'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('submitCount')));
    await tester.pumpAndSettle();
    expect(posts, isEmpty);
    await tester.tap(find.byKey(const Key('confirmSubmit')));
    await tester.pumpAndSettle();
    expect(posts.single['submit'], true);
  });
}
