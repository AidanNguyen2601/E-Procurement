import 'dart:convert';

import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/screens/stock_request.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';

http.Response json(Object body, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': 'application/json'});

void main() {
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
            return json({'id': 9, 'message': 'Đã lập XK-9.'});
          }
          if (path == 'stock-requests/items') {
            final pen = {'id': 1, 'code': 'VT01', 'name': 'Bút bi', 'unit': 'Hộp', 'onHand': 12.5};
            final paper = {'id': 2, 'code': 'VT02', 'name': 'Giấy A4', 'unit': 'Ram', 'onHand': 40};
            return json(req.url.queryParameters['q'] == 'giấy' ? [paper] : [pen, paper]);
          }
          return json({
            'warehouses': [
              {'id': 5, 'name': 'Kho chính'}
            ],
            'items': [
              {'id': 3, 'number': 'XK-3', 'title': 'Văn phòng phẩm', 'date': '2026-12-20T00:00:00', 'status': 'Chờ trưởng bộ phận duyệt', 'warehouse': 'Kho chính', 'lines': 2, 'canCancel': true}
            ]
          });
        }));
    await api.restore();
    return (api, posts);
  }

  testWidgets('lập phiếu: giữ số đã nhập khi tìm mặt hàng khác, chỉ gửi dòng có số', (tester) async {
    final (api, posts) = await setup();
    await tester.pumpWidget(MaterialApp(home: StockRequestListScreen(api: api, requireSignature: false)));
    await tester.pumpAndSettle();
    expect(find.text('Văn phòng phẩm'), findsOneWidget);
    await tester.tap(find.byKey(const Key('newStockRequest')));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('submitStockRequest')));
    await tester.pumpAndSettle();
    expect(find.text('Nhập số lượng cho ít nhất một mặt hàng.'), findsOneWidget);

    await tester.enterText(find.byKey(const Key('need1')), '2,5');
    await tester.enterText(find.byKey(const Key('searchItems')), 'giấy');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('need1')), findsOneWidget);
    await tester.tap(find.byKey(const Key('submitStockRequest')));
    await tester.pumpAndSettle();
    expect(posts.single['path'], 'stock-requests');
    expect(posts.single['warehouseId'], 5);
    expect(posts.single['lines'], [
      {'itemId': 1, 'quantity': 2.5}
    ]);
  });

  testWidgets('hủy phiếu gửi lý do', (tester) async {
    final (api, posts) = await setup();
    await tester.pumpWidget(MaterialApp(home: StockRequestListScreen(api: api, requireSignature: false)));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('cancel3')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('cancelReason')), 'lập nhầm');
    await tester.tap(find.byKey(const Key('confirmCancel')));
    await tester.pumpAndSettle();
    expect(posts.single, {'path': 'stock-requests/3/cancel', 'reason': 'lập nhầm'});
  });
}
