import 'dart:convert';

import 'package:eprocurement_mobile/api.dart';
import 'dart:typed_data';

import 'package:eprocurement_mobile/l10n.dart';
import 'package:eprocurement_mobile/photos.dart';
import 'package:eprocurement_mobile/scanner.dart';
import 'package:eprocurement_mobile/screens/receiving.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';

http.Response json(Object body, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': 'application/json'});

Future<Api> signedIn(http.Client client) async {
  final store = MemorySessionStore();
  await store.write('token', 't');
  final api = Api(store: store, client: client);
  await api.restore();
  return api;
}

void main() {
  narrowScreens();
  void Function(String)? scan;
  Widget fakeCamera(BuildContext c, void Function(String) onCode, TorchControl t) {
    scan = onCode;
    return const SizedBox.expand();
  }

  final order = {
    'id': 7,
    'number': 'PO-7',
    'vendor': 'Công ty ABC',
    'deliveryDate': '2026-12-01T00:00:00',
    'address': 'Kho 1',
    'lines': [
      {'id': 70, 'itemCode': 'VT01', 'barcode': '8934', 'description': 'Giấy A4', 'unit': 'Ram', 'ordered': 5, 'received': 3, 'remaining': 2, 'inspect': false},
      {'id': 71, 'itemCode': 'VT02', 'barcode': null, 'description': 'Bút bi', 'unit': 'Hộp', 'ordered': 10, 'received': 0, 'remaining': 10, 'inspect': false},
    ]
  };

  tearDown(() => Lang.en = false);

  Future<(Api, List<Map<String, dynamic>>)> setup({bool canReceive = true, Map<String, http.Response Function()>? extra}) async {
    final posts = <Map<String, dynamic>>[];
    final api = await signedIn(MockClient((req) async {
      final path = req.url.path.replaceFirst('/api/mobile/', '');
      final query = req.url.queryParameters;
      if (path == 'receiving/orders' && req.method == 'GET') {
        return json({
          'canReceive': canReceive,
          'items': canReceive
              ? [
                  {'id': 7, 'number': 'PO-7', 'vendor': 'Công ty ABC', 'deliveryDate': '2026-11-01T00:00:00', 'status': 'Đã gửi NCC', 'lines': 2, 'open': 2, 'late': true}
                ]
              : []
        });
      }
      if (path == 'receiving/orders/7' && req.method == 'GET') return json(order);
      if (path == 'receiving/orders/7' && req.method == 'POST') {
        posts.add(jsonDecode(req.body) as Map<String, dynamic>);
        return json({'number': 'GRN-9', 'status': 'Nhận một phần', 'complete': false, 'message': 'Đã lập GRN-9.', 'info': null});
      }
      if (path == 'receiving/lookup') {
        final code = query['code'];
        if (code == 'EPROC:PO:PO-7') return json({'kind': 'order', 'orderId': 7, 'number': 'PO-7'});
        if (code == 'MULTI') {
          return json({
            'kind': 'item', 'id': 1, 'code': 'X', 'name': 'Nhiều đơn',
            'lines': [
              {'orderId': 7, 'orderNumber': 'PO-7', 'lineId': 70, 'remaining': 1},
              {'orderId': 8, 'orderNumber': 'PO-8', 'lineId': 80, 'remaining': 1}
            ]
          });
        }
        if (code == 'OTHER') return json({'kind': 'item', 'id': 2, 'code': 'Y', 'name': 'Mực in', 'lines': []});
        return json({'error': 'Không nhận ra mã này.'}, 404);
      }
      return json({'error': 'không có'}, 404);
    }));
    return (api, posts);
  }

  testWidgets('danh sách đơn chờ nhận; tài khoản không có quyền thì báo rõ', (tester) async {
    final (api, _) = await setup(canReceive: false);
    await tester.pumpWidget(MaterialApp(home: ReceivingListScreen(api: api)));
    await tester.pumpAndSettle();
    expect(find.text('Tài khoản này không lập phiếu nhận hàng.'), findsOneWidget);
    expect(find.byKey(const Key('scanOrder')), findsNothing);
  });

  testWidgets('quét mã QR của đơn mở thẳng màn nhận hàng của đơn đó', (tester) async {
    final (api, _) = await setup();
    await tester.pumpWidget(MaterialApp(home: ReceivingListScreen(api: api, cameraBuilder: fakeCamera)));
    await tester.pumpAndSettle();
    expect(find.text('PO-7'), findsOneWidget);
    expect(find.text('Trễ hạn giao'), findsOneWidget);

    await tester.tap(find.byKey(const Key('scanOrder')));
    await tester.pumpAndSettle();
    scan!('EPROC:PO:PO-7');
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('line70')), findsOneWidget, reason: 'đã mở màn nhận hàng của PO-7');
    expect(find.text('Giấy A4'), findsOneWidget);
  });

  testWidgets('quét mã hàng nhiều đơn / không nhận ra: báo lỗi, không mở nhầm đơn', (tester) async {
    final (api, _) = await setup();
    await tester.pumpWidget(MaterialApp(home: ReceivingListScreen(api: api, cameraBuilder: fakeCamera)));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('scanOrder')));
    await tester.pumpAndSettle();
    scan!('MULTI');
    await tester.pumpAndSettle();
    expect(find.textContaining('Mặt hàng có ở nhiều đơn'), findsOneWidget);
    scan!('OTHER');
    await tester.pumpAndSettle();
    expect(find.text('Không có đơn nào đang chờ nhận mặt hàng này.'), findsOneWidget);
    scan!('lạ-hoắc');
    await tester.pumpAndSettle();
    expect(find.text('Không nhận ra mã này.'), findsOneWidget);
  });

  testWidgets('quét từng sản phẩm cộng 1, vượt số còn lại bị chặn, lập phiếu gửi đúng số liệu', (tester) async {
    final (api, posts) = await setup();
    await tester.pumpWidget(MaterialApp(home: ReceivingOrderScreen(api: api, orderId: 7, cameraBuilder: fakeCamera)));
    await tester.pumpAndSettle();
    expect(find.text('Nhập hoặc quét số lượng nhận'), findsOneWidget);
    expect(tester.widget<FilledButton>(find.byKey(const Key('submitReceipt'))).onPressed, isNull);

    await tester.tap(find.byKey(const Key('scanLines')));
    await tester.pumpAndSettle();
    scan!('8934');
    await tester.pumpAndSettle();
    expect(find.textContaining('+1 Giấy A4'), findsOneWidget);
    // cùng một mã liền nhau trong 2 giây coi là một lần quét (camera đọc lặp)
    scan!('8934');
    await tester.pumpAndSettle();
    expect(find.textContaining('→ 1/2'), findsOneWidget);
    await tester.tap(find.byKey(const Key('typeCode')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('manualCode')), 'vt01'); // mã hàng gõ tay, không phân biệt hoa thường
    await tester.tap(find.byKey(const Key('manualOk')));
    await tester.pumpAndSettle();
    expect(find.textContaining('→ 2/2'), findsOneWidget);
    await tester.tap(find.byKey(const Key('typeCode')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('manualCode')), '8934');
    await tester.tap(find.byKey(const Key('manualOk')));
    await tester.pumpAndSettle();
    expect(find.textContaining('đã đủ số lượng còn lại'), findsOneWidget, reason: 'không cộng quá số còn lại');
    scan!('EPROC:PO:PO-7');
    await tester.pumpAndSettle();
    expect(find.textContaining('mã QR của đơn này'), findsOneWidget);
    await tester.tap(find.byKey(const Key('scanDone')));
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('scanDone')), findsNothing, reason: 'màn quét phải đóng');
    expect(tester.widget<TextField>(find.byKey(const Key('accepted70'))).controller!.text, '2');
    await tester.enterText(find.byKey(const Key('deliveryNote')), 'PGH-99');
    await tester.ensureVisible(find.byKey(const Key('plus71')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('plus71')));
    await tester.pump();
    await tester.tap(find.byKey(const Key('submitReceipt')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('confirmReceive')));
    await tester.pumpAndSettle();

    expect(posts, hasLength(1));
    final body = posts.single;
    expect(body['deliveryNoteNo'], 'PGH-99');
    final lines = (body['lines'] as List).cast<Map<String, dynamic>>();
    expect(lines.map((l) => [l['lineId'], l['accepted']]), [[70, 2], [71, 1]]);
  });

  // ảnh PNG 1x1 hợp lệ
  final png = Uint8List.fromList(base64Decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg=='));

  testWidgets('chụp ảnh hàng nhận: hiện ảnh nhỏ, xóa được, gửi lên phiếu vừa lập, báo số ảnh đã đính kèm', (tester) async {
    final uploads = <String>[];
    final api = await signedIn(MockClient((req) async {
      final path = req.url.path.replaceFirst('/api/mobile/', '');
      if (path == 'receiving/orders/7' && req.method == 'GET') return json(order);
      if (path == 'receiving/orders/7' && req.method == 'POST') return json({'number': 'GRN-9', 'status': 'Nhận một phần', 'complete': false, 'message': 'Đã lập GRN-9.', 'info': null});
      if (path == 'receiving/receipts/GRN-9/photos' && req.method == 'POST') {
        uploads.add(req.headers['content-type'] ?? '');
        return uploads.length == 3 ? json({'error': 'Đã quá 48 giờ'}, 403) : json({'count': uploads.length});
      }
      return json({'error': 'không có'}, 404);
    }));
    var asked = 0;
    final taken = <PhotoOrigin>[];
    Future<PickedPhoto?> source(PhotoOrigin o) async {
      taken.add(o);
      return ++asked == 4 ? null : PickedPhoto('a$asked.png', png);   // lần thứ 4 người dùng bỏ qua
    }

    String? result;
    await tester.pumpWidget(MaterialApp(home: Builder(builder: (c) => Scaffold(body: Center(child: TextButton(
        onPressed: () async => result = await Navigator.of(c).push<String>(MaterialPageRoute(builder: (_) => ReceivingOrderScreen(api: api, orderId: 7, photoSource: source))),
        child: const Text('mở')))))));
    await tester.tap(find.text('mở'));
    await tester.pumpAndSettle();

    await tester.ensureVisible(find.byKey(const Key('addPhotoCamera')));
    await tester.tap(find.byKey(const Key('addPhotoCamera')));
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(const Key('addPhotoGallery')));
    await tester.tap(find.byKey(const Key('addPhotoGallery')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('addPhotoCamera')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('addPhotoCamera')));   // bỏ qua: không thêm
    await tester.pumpAndSettle();
    expect(taken, [PhotoOrigin.camera, PhotoOrigin.gallery, PhotoOrigin.camera, PhotoOrigin.camera]);
    expect(find.byKey(const Key('photo2')), findsOneWidget);
    expect(find.byKey(const Key('photo3')), findsNothing);
    await tester.tap(find.byKey(const Key('removePhoto0')));
    await tester.pump();
    expect(find.byKey(const Key('photo1')), findsOneWidget);
    expect(find.byKey(const Key('photo2')), findsNothing);
    await tester.tap(find.byKey(const Key('addPhotoCamera')));
    await tester.pumpAndSettle();

    await tester.ensureVisible(find.byKey(const Key('plus71')));
    await tester.tap(find.byKey(const Key('plus71')));
    await tester.pump();
    await tester.tap(find.byKey(const Key('submitReceipt')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('confirmReceive')));
    await tester.pumpAndSettle();

    expect(uploads, hasLength(3));
    expect(uploads.every((c) => c.startsWith('multipart/form-data')), isTrue);
    expect(result, contains('Đã lập GRN-9.'));
    expect(result, contains('1 ảnh chưa gửi được'), reason: 'ảnh thứ ba bị từ chối nên phải được báo');
  });

  testWidgets('nhiều kho: chọn kho nhập và gửi kèm phiếu; một kho thì không hiện ô chọn', (tester) async {
    Map<String, dynamic>? posted;
    final api = await signedIn(MockClient((req) async {
      final path = req.url.path.replaceFirst('/api/mobile/', '');
      if (path == 'receiving/orders/7' && req.method == 'GET') {
        return json({...order, 'warehouses': [{'id': 1, 'name': 'Kho chính', 'isDefault': true}, {'id': 2, 'name': 'Kho Hà Nội', 'isDefault': false}]});
      }
      if (path == 'receiving/orders/7') { posted = jsonDecode(req.body) as Map<String, dynamic>; return json({'number': 'GRN-9', 'message': 'Đã lập GRN-9.', 'info': null}); }
      return json({'error': 'không có'}, 404);
    }));
    await tester.pumpWidget(MaterialApp(home: Builder(builder: (c) => Scaffold(body: Center(child: TextButton(
        onPressed: () => Navigator.of(c).push<String>(MaterialPageRoute(builder: (_) => ReceivingOrderScreen(api: api, orderId: 7))), child: const Text('mở')))))));
    await tester.tap(find.text('mở'));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('warehouse')), findsOneWidget);
    await tester.drag(find.byType(ListView), const Offset(0, -400));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('plus71')));
    await tester.pump();
    await tester.drag(find.byType(ListView), const Offset(0, 600));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('warehouse')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Kho Hà Nội').last);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('submitReceipt')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('confirmReceive')));
    await tester.pumpAndSettle();
    expect(posted!['warehouseId'], 2);

    final single = await signedIn(MockClient((req) async => json(order)));
    await tester.pumpWidget(MaterialApp(home: ReceivingOrderScreen(api: single, orderId: 7)));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('warehouse')), findsNothing);
  });

  testWidgets('không có ảnh: phiếu nhận lập bình thường, không gọi tải ảnh', (tester) async {
    var photoCalls = 0;
    final api = await signedIn(MockClient((req) async {
      final path = req.url.path.replaceFirst('/api/mobile/', '');
      if (path == 'receiving/orders/7' && req.method == 'GET') return json(order);
      if (path == 'receiving/orders/7') return json({'number': 'GRN-9', 'message': 'Đã lập GRN-9.', 'info': null});
      if (path.endsWith('/photos')) photoCalls++;
      return json({'error': 'không có'}, 404);
    }));
    await tester.pumpWidget(MaterialApp(home: ReceivingOrderScreen(api: api, orderId: 7)));
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(const Key('plus71')));
    await tester.tap(find.byKey(const Key('plus71')));
    await tester.pump();
    await tester.tap(find.byKey(const Key('submitReceipt')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('confirmReceive')));
    await tester.pumpAndSettle();
    expect(photoCalls, 0);
  });

  testWidgets('nhập quá số còn lại: ô báo lỗi và nút lập phiếu bị khóa', (tester) async {
    final (api, posts) = await setup();
    await tester.pumpWidget(MaterialApp(home: ReceivingOrderScreen(api: api, orderId: 7)));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('accepted70')), '3');
    await tester.pump();
    expect(find.text('Quá số còn lại'), findsOneWidget);
    expect(tester.widget<FilledButton>(find.byKey(const Key('submitReceipt'))).onPressed, isNull);
    expect(posts, isEmpty);
  });

  testWidgets('mở đơn bằng mã hàng đã quét ở danh sách: tự cộng 1 cho dòng khớp', (tester) async {
    final (api, _) = await setup();
    await tester.pumpWidget(MaterialApp(home: ReceivingOrderScreen(api: api, orderId: 7, initialCode: '8934')));
    await tester.pumpAndSettle();
    expect(tester.widget<TextField>(find.byKey(const Key('accepted70'))).controller!.text, '1');
  });
}

void narrowScreens() {
  testWidgets('màn nhận hàng và màn quét không tràn trên điện thoại nhỏ (320px, tiếng Anh, chữ to)', (tester) async {
    tester.view.physicalSize = const Size(320, 640);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    Lang.en = true;
    final posts = <Map<String, dynamic>>[];
    final api = await signedIn(MockClient((req) async {
      final path = req.url.path.replaceFirst('/api/mobile/', '');
      if (path == 'receiving/orders') {
        return json({'canReceive': true, 'items': [{'id': 7, 'number': 'PO-2026-000007', 'vendor': 'Công ty Thương mại và Dịch vụ ABC rất dài', 'deliveryDate': '2026-11-01T00:00:00', 'status': 'x', 'lines': 12, 'open': 12, 'late': true}]});
      }
      posts.add({});
      return json({
        'id': 7, 'number': 'PO-2026-000007', 'vendor': 'Công ty Thương mại và Dịch vụ ABC rất dài', 'deliveryDate': '2026-12-01T00:00:00', 'address': 'Kho trung tâm, số 1 đường rất dài',
        'lines': [
          {'id': 70, 'itemCode': 'VT-GIAY-A4-70GSM', 'barcode': '8934563138165', 'description': 'Giấy photocopy A4 70gsm loại tốt nhất thị trường', 'unit': 'Ram', 'ordered': 500, 'received': 300, 'remaining': 200, 'inspect': false}
        ]
      });
    }));
    for (final scale in [1.0, 1.6]) {
      await tester.pumpWidget(MediaQuery(
        data: MediaQueryData(size: const Size(320, 640), textScaler: TextScaler.linear(scale)),
        child: MaterialApp(home: ReceivingListScreen(api: api)),
      ));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull, reason: 'danh sách đơn, chữ x$scale');
      await tester.pumpWidget(MediaQuery(
        data: MediaQueryData(size: const Size(320, 640), textScaler: TextScaler.linear(scale)),
        child: MaterialApp(home: ReceivingOrderScreen(api: api, orderId: 7)),
      ));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull, reason: 'nhận hàng, chữ x$scale');
      await tester.tap(find.byKey(const Key('scanLines')));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull, reason: 'màn quét, chữ x$scale');
      await tester.tap(find.byKey(const Key('scanDone')));
      await tester.pumpAndSettle();
    }
  });
}
