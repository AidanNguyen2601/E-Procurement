import 'dart:convert';

import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/scanner.dart';
import 'package:eprocurement_mobile/screens/transfer.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';

http.Response json(Object body, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': 'application/json'});

void main() {
  testWidgets('quét mã thêm hàng, quét trùng trong 2 giây chỉ tính một lần, mã lạ báo lỗi; lập phiếu gửi đúng kho và số', (tester) async {
    void Function(String)? scan;
    Widget camera(BuildContext c, void Function(String) onCode, TorchControl t) {
      scan = onCode;
      return const SizedBox.expand();
    }

    final posts = <Map<String, dynamic>>[];
    String? seenWarehouse;
    final store = MemorySessionStore();
    await store.write('token', 't');
    final api = Api(
        store: store,
        client: MockClient((req) async {
          final path = req.url.path.replaceFirst('/api/mobile/', '');
          if (path == 'stock/item') {
            if (req.url.queryParameters['code'] != '8934') return json({'error': 'Không tìm thấy mặt hàng'}, 404);
            seenWarehouse = req.url.queryParameters['warehouseId'];
            return json({'id': 5, 'code': 'VT01', 'name': 'Giấy A4', 'unit': 'Ram', 'onHand': 40});
          }
          posts.add(jsonDecode(req.body) as Map<String, dynamic>);
          return json({'id': 9, 'number': 'CK-9', 'message': 'Đã lập CK-9'});
        }));
    await api.restore();
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: Builder(builder: (context) => TextButton(
        onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => TransferScreen(api: api, cameraBuilder: camera, warehouses: const [
              {'id': 1, 'name': 'Kho chính'},
              {'id': 2, 'name': 'Kho 2'}
            ]))),
        child: const Text('mở'))))));
    await tester.tap(find.text('mở'));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('scanTransfer')));
    await tester.pumpAndSettle();
    scan!('8934');
    await tester.pumpAndSettle();
    scan!('8934');
    await tester.pumpAndSettle();
    scan!('KHONG-CO');
    await tester.pumpAndSettle();
    expect(find.textContaining('Không tìm thấy'), findsOneWidget);
    await tester.tap(find.byKey(const Key('scanDone')));
    await tester.pumpAndSettle();
    expect(tester.widget<TextField>(find.byKey(const Key('qty5'))).controller!.text, '1');   // camera đọc lại cùng mã trong 2 giây: chỉ tính một lần
    expect(seenWarehouse, '1');

    await tester.tap(find.byKey(const Key('submitTransfer')));
    await tester.pumpAndSettle();
    expect(posts.single, {
      'fromWarehouseId': 1,
      'toWarehouseId': 2,
      'lines': [
        {'itemId': 5, 'quantity': 1.0}
      ]
    });
  });
}
