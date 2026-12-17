import 'dart:convert';

import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/screens/stock_issue.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';

http.Response json(Object body, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': 'application/json'});

void main() {
  testWidgets('xuất theo phiếu: mặc định xuất tối đa bằng tồn, chọn lô, phải xác nhận', (tester) async {
    final posts = <Map<String, dynamic>>[];
    final store = MemorySessionStore();
    await store.write('token', 't');
    final api = Api(
        store: store,
        client: MockClient((req) async {
          if (req.method == 'POST') {
            posts.add(jsonDecode(req.body) as Map<String, dynamic>);
            return json({'message': 'Đã xuất kho theo XK-4.'});
          }
          return json({
            'id': 4, 'number': 'XK-4', 'title': 'VPP', 'department': 'P1', 'warehouse': 'Kho chính', 'auto': 'auto', 'none': 'none',
            'lines': [
              {'id': 40, 'name': 'Giấy A4', 'code': 'VT02', 'unit': 'Ram', 'requested': 10, 'onHand': 6,
                'lots': [
                  {'key': '20270101|L1', 'lotNo': 'L1', 'expiry': '2027-01-01T00:00:00', 'qty': 4, 'expired': false},
                  {'key': '20261201|L0', 'lotNo': 'L0', 'expiry': '2026-12-01T00:00:00', 'qty': 2, 'expired': true}
                ]},
              {'id': 41, 'name': 'Bút', 'code': 'VT01', 'unit': 'Hộp', 'requested': 2, 'onHand': 9, 'lots': []}
            ]
          });
        }));
    await api.restore();
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: Builder(builder: (context) => TextButton(
        onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => StockIssueScreen(api: api, id: 4))), child: const Text('mở'))))));
    await tester.tap(find.text('mở'));
    await tester.pumpAndSettle();
    expect(tester.widget<TextField>(find.byKey(const Key('issue40'))).controller!.text, '6');
    expect(tester.widget<TextField>(find.byKey(const Key('issue41'))).controller!.text, '2');
    expect(find.byKey(const Key('lot41')), findsNothing);

    await tester.tap(find.byKey(const Key('lot40')));
    await tester.pumpAndSettle();
    await tester.tap(find.textContaining('L1').last);
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('issue40')), '4');
    await tester.tap(find.byKey(const Key('submitIssue')));
    await tester.pumpAndSettle();
    expect(posts, isEmpty);
    await tester.tap(find.byKey(const Key('confirmIssue')));
    await tester.pumpAndSettle();
    expect(posts.single['lines'], [
      {'lineId': 40, 'quantity': 4.0, 'lot': '20270101|L1'},
      {'lineId': 41, 'quantity': 2.0, 'lot': 'auto'}
    ]);
  });
}
