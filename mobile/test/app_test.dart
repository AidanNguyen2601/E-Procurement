import 'dart:convert';

import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/format.dart';
import 'package:eprocurement_mobile/main.dart';
import 'package:material_ui/material_ui.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

http.Response json(Object body, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': 'application/json'});

/// Máy chủ giả: đủ cho luồng đăng nhập → chờ duyệt → duyệt.
MockClient server(List<http.Request> seen) {
  var approved = false;
  return MockClient((request) async {
    seen.add(request);
    final path = request.url.path.replaceFirst('/api/mobile/', '');
    final body = request.body.isEmpty ? const <String, dynamic>{} : jsonDecode(request.body) as Map<String, dynamic>;
    switch (path) {
      case 'auth/login':
        return body['password'] == 'dung' ? json({'token': 't1'}) : json({'error': 'Sai mật khẩu.'}, 401);
      case 'me':
        return json({
          'fullName': 'Nguyễn Duyệt',
          'role': 'Trưởng bộ phận',
          'department': 'CNTT',
          'canApprove': true,
          'requireSignature': true,
          'unread': 0,
          'entityId': 1,
          'entities': [
            {'id': 1, 'code': 'HQ', 'name': 'HQ'}
          ]
        });
      case 'home':
        return json({'tasks': [], 'stats': []});
      case 'approvals':
        return json({
          'items': approved
              ? []
              : [
                  {
                    'type': 'pr',
                    'id': 7,
                    'number': 'PR-1',
                    'title': 'Mua máy in',
                    'subtitle': 'An · CNTT',
                    'amount': 1500000,
                    'date': '2026-12-01T08:00:00'
                  }
                ],
          'others': []
        });
      case 'purchase-requests/7':
        return json({
          'type': 'pr',
          'id': 7,
          'number': 'PR-1',
          'title': 'Mua máy in',
          'status': 'Chờ duyệt',
          'amount': 1500000,
          'fields': [],
          'lines': [],
          'history': [],
          'canDecide': true,
          'warningBlocks': false
        });
      case 'purchase-requests/7/decision':
        if (body['password'] != 'dung') return json({'error': 'Mật khẩu ký không đúng.'}, 400);
        approved = true;
        return json({'message': 'PR-1: Đã duyệt.'});
      default:
        return json({'error': 'không có'}, 404);
    }
  });
}

void main() {
  test('định dạng tiền, số lượng, ngày kiểu Việt Nam', () {
    expect(money(1234567), '1.234.567 đ');
    expect(money(-500), '-500 đ');
    expect(quantity(2.5), '2,5');
    expect(quantity(3.0), '3');
    expect(day('2026-12-07T09:05:00'), '07/12/2026');
    expect(dayTime('2026-12-07T09:05:00'), '07/12/2026 09:05');
  });

  test('phiên bị máy chủ từ chối thì xóa mã đã lưu', () async {
    final store = MemorySessionStore();
    await store.write('token', 'cu');
    final api = Api(store: store, client: MockClient((_) async => json({'error': 'Phiên đã hết hạn.'}, 401)));
    String? told;
    api.onSignedOut = (m) => told = m;
    await api.restore();
    await expectLater(api.object('me'), throwsA(isA<ApiException>()));
    expect(api.signedIn, isFalse);
    expect(await store.read('token'), isNull);
    expect(told, 'Phiên đã hết hạn.');
  });

  testWidgets('đăng nhập sai báo lỗi; đăng nhập đúng rồi duyệt đề nghị bằng mật khẩu ký', (tester) async {
    final seen = <http.Request>[];
    await tester.pumpWidget(EProcApp(api: Api(store: MemorySessionStore(), client: server(seen))));
    await tester.pumpAndSettle();

    await tester.enterText(find.byKey(const Key('username')), 'approver');
    await tester.enterText(find.byKey(const Key('password')), 'sai');
    await tester.tap(find.byKey(const Key('signIn')));
    await tester.pumpAndSettle();
    expect(find.text('Sai mật khẩu.'), findsOneWidget);

    await tester.enterText(find.byKey(const Key('password')), 'dung');
    await tester.tap(find.byKey(const Key('signIn')));
    await tester.pumpAndSettle();

    await tester.tap(find.text('Chờ duyệt'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Mua máy in'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('approve')));
    await tester.pumpAndSettle();

    await tester.enterText(find.byKey(const Key('signPassword')), 'sai');
    await tester.tap(find.byKey(const Key('confirm')));
    await tester.pumpAndSettle();
    expect(find.text('Mật khẩu ký không đúng.'), findsOneWidget);

    await tester.enterText(find.byKey(const Key('signPassword')), 'dung');
    await tester.tap(find.byKey(const Key('confirm')));
    await tester.pumpAndSettle();
    expect(find.text('PR-1: Đã duyệt.'), findsOneWidget);
    expect(find.text('Mua máy in'), findsNothing);
    expect(seen.last.headers['Authorization'], 'Bearer t1');
  });
}
