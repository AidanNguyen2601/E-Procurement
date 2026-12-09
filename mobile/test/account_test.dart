import 'dart:async';
import 'dart:convert';

import 'package:eprocurement_mobile/alerts.dart';
import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/attachments.dart';
import 'package:eprocurement_mobile/main.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';

http.Response json(Object body, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': 'application/json'});

const me = {
  'username': 'u',
  'fullName': 'Người Dùng',
  'role': 'Ban Giám đốc',
  'department': 'BGĐ',
  'canApprove': true,
  'requireSignature': true,
  'unread': 0,
  'entityId': 1,
  'entities': [
    {'id': 1, 'code': 'HQ', 'name': 'HQ'}
  ]
};

const doc = {
  'number': 'PR-7',
  'title': 'Mua máy in',
  'status': 'Chờ duyệt',
  'amount': 1500000,
  'fields': [],
  'lines': [],
  'history': [],
  'canDecide': false,
  'warningBlocks': false
};

class TapAlerts implements Alerts {
  final controller = StreamController<String>.broadcast();
  String? launch;
  @override
  Future<void> start() async {}
  @override
  Future<void> stop() async {}
  @override
  Future<void> show(int id, String title, String? body, {String? payload}) async {}
  @override
  Stream<String> get taps => controller.stream;
  @override
  Future<String?> launchPayload() async {
    final p = launch;
    launch = null;
    return p;
  }
}

/// Máy chủ giả; [online] đổi được giữa chừng để thử mất mạng.
class Fake {
  bool online = true;
  final requests = <String>[];
  late final client = MockClient((request) async {
    if (!online) throw http.ClientException('không có mạng');
    final path = request.url.path.replaceFirst('/api/mobile/', '');
    requests.add('${request.method} $path${request.url.hasQuery ? '?${request.url.query}' : ''}');
    final body = request.body.isEmpty ? <String, dynamic>{} : jsonDecode(request.body) as Map<String, dynamic>;
    return answer(path, body) ?? json({'error': 'không có'}, 404);
  });
  http.Response? Function(String path, Map<String, dynamic> body) answer = (_, __) => null;
}

Fake server([http.Response? Function(String, Map<String, dynamic>)? extra]) {
  final f = Fake();
  f.answer = (path, body) =>
      extra?.call(path, body) ??
      switch (path) {
        'me' => json(me),
        'home' => json({'tasks': [], 'stats': []}),
        'notifications' || 'purchase-requests/mine' => json([]),
        'approvals' => json({'items': [], 'others': []}),
        'purchase-requests/7' => json(doc),
        _ => null,
      };
  return f;
}

Future<Api> signedIn(http.Client client, {SessionStore? store}) async {
  final s = store ?? MemorySessionStore();
  await s.write('token', 't');
  final api = Api(store: s, client: client);
  await api.restore();
  return api;
}

void main() {
  test('mất mạng: trả bản đã lưu và báo thời điểm; có mạng lại thì hết báo; đăng xuất xóa sạch', () async {
    final f = server();
    final store = MemorySessionStore();
    final api = await signedIn(f.client, store: store);
    expect((await api.object('me'))['fullName'], 'Người Dùng');
    await Future<void>.delayed(Duration.zero);

    f.online = false;
    expect((await api.object('me'))['fullName'], 'Người Dùng');
    expect(api.staleSince.value, isNotNull);
    await expectLater(api.object('me', cache: false), throwsA(isA<ApiException>()),
        reason: 'thông báo / thiết bị luôn lấy mới');
    await expectLater(api.object('home'), throwsA(isA<ApiException>()),
        reason: 'chưa từng tải thì không có gì để hiện');

    f.online = true;
    await api.object('me');
    expect(api.staleSince.value, isNull);

    f.online = false;
    await api.forget();
    await expectLater(api.object('me'), throwsA(isA<ApiException>()),
        reason: 'dữ liệu nghiệp vụ không ở lại máy sau khi đăng xuất');
  });

  test('bộ nhớ đệm tách theo pháp nhân', () async {
    final f = server();
    final api = await signedIn(f.client);
    api.entity = '1';
    await api.object('me');
    await Future<void>.delayed(Duration.zero);
    f.online = false;
    api.entity = '2';
    await expectLater(api.object('me'), throwsA(isA<ApiException>()));
    api.entity = '1';
    expect((await api.object('me'))['fullName'], 'Người Dùng');
  });

  testWidgets('ngoại tuyến: vẫn xem được dữ liệu cũ kèm dải báo; có mạng lại thì tự tải mới', (tester) async {
    final f = server();
    final api = await signedIn(f.client);
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    expect(find.textContaining('Đang ngoại tuyến'), findsNothing);

    f.online = false;
    await tester.tap(find.text('Đề nghị'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Trang chủ'));
    await tester.pumpAndSettle();
    expect(find.text('Không có việc đang chờ.'), findsOneWidget, reason: 'trang chủ đã tải trước đó vẫn hiện');
    expect(find.textContaining('Đang ngoại tuyến'), findsOneWidget);

    f.online = true;
    await tester.tap(find.text('Thử lại'));
    await tester.pumpAndSettle();
    expect(find.textContaining('Đang ngoại tuyến'), findsNothing);
  });

  testWidgets('bấm thông báo: mở đúng hồ sơ; thông báo gộp mở thẻ Thông báo; mở ứng dụng từ thông báo khi đã đóng',
      (tester) async {
    final alerts = TapAlerts();
    final f = server();
    final api = await signedIn(f.client);
    await tester.pumpWidget(EProcApp(api: api, alerts: alerts));
    await tester.pumpAndSettle();

    alerts.controller.add('pr:7');
    await tester.pumpAndSettle();
    expect(find.text('PR-7'), findsOneWidget);
    expect(find.text('Mua máy in'), findsOneWidget);

    alerts.controller.add('notifications');
    await tester.pumpAndSettle();
    expect(find.text('PR-7'), findsNothing, reason: 'đóng hồ sơ đang mở');
    expect(find.text('Chưa có thông báo.'), findsOneWidget);
  });

  testWidgets('mở ứng dụng bằng thông báo (đã đóng hẳn) vào thẳng hồ sơ', (tester) async {
    final alerts = TapAlerts()..launch = 'pr:7';
    final api = await signedIn(server().client);
    await tester.pumpWidget(EProcApp(api: api, alerts: alerts));
    await tester.pumpAndSettle();
    expect(find.text('PR-7'), findsOneWidget);
  });

  testWidgets('thiết bị đăng nhập: thu hồi thiết bị khác; thu hồi chính máy này thì đăng xuất', (tester) async {
    var devices = [
      {
        'id': 1,
        'device': 'Flutter',
        'created': '2026-12-01T08:00:00',
        'lastUsed': '2026-12-08T09:00:00',
        'current': true
      },
      {
        'id': 2,
        'device': 'Máy cũ',
        'created': '2026-11-01T08:00:00',
        'lastUsed': '2026-11-20T09:00:00',
        'current': false
      },
    ];
    final f = server((path, _) {
      if (path == 'sessions') return json(devices);
      if (path == 'sessions/2/revoke') {
        devices = devices.where((d) => d['id'] != 2).toList();
        return json({'current': false});
      }
      if (path == 'sessions/1/revoke') return json({'current': true});
      return null;
    });
    final api = await signedIn(f.client);
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('account')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Thiết bị đăng nhập'));
    await tester.pumpAndSettle();
    expect(find.text('Thiết bị này'), findsOneWidget);
    expect(find.text('Máy cũ'), findsOneWidget);

    await tester.tap(find.byKey(const Key('revoke2')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('confirmRevoke')));
    await tester.pumpAndSettle();
    expect(find.text('Máy cũ'), findsNothing);
    expect(f.requests, contains('POST sessions/2/revoke'));

    await tester.tap(find.byKey(const Key('revoke1')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('confirmRevoke')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('signIn')), findsOneWidget, reason: 'quay về màn hình đăng nhập');
    expect(api.signedIn, isFalse);
  });

  testWidgets('xác thực hai lớp: bật, hiện mã khôi phục; tắt cần mật khẩu và mã', (tester) async {
    var enabled = false;
    final f = server((path, body) {
      switch (path) {
        case 'auth/2fa':
          return json({'enabled': enabled, 'required': false, 'recoveryLeft': 10});
        case 'auth/2fa/start':
          return json(
              {'secret': 'ABCDEFGHIJKLMNOP', 'uri': 'otpauth://totp/x', 'issuer': 'E-Procurement', 'account': 'u'});
        case 'auth/2fa/confirm':
          if (body['code'] != '123456') return json({'error': 'Mã không đúng.'}, 400);
          enabled = true;
          return json({
            'recoveryCodes': ['AAAA-1111', 'BBBB-2222']
          });
        case 'auth/2fa/disable':
          if (body['password'] != 'mk' || body['code'] != '654321') {
            return json({'error': 'Mật khẩu hoặc mã xác thực không đúng.'}, 400);
          }
          enabled = false;
          return json({});
      }
      return null;
    });
    final api = await signedIn(f.client);
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('account')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Xác thực hai lớp'));
    await tester.pumpAndSettle();
    expect(find.text('Chưa bật'), findsOneWidget);

    await tester.tap(find.byKey(const Key('start2fa')));
    await tester.pumpAndSettle();
    expect(find.text('ABCD EFGH IJKL MNOP'), findsOneWidget, reason: 'khóa chia nhóm 4 ký tự cho dễ nhập');
    await tester.enterText(find.byKey(const Key('code2fa')), '000000');
    await tester.tap(find.byKey(const Key('confirm2fa')));
    await tester.pumpAndSettle();
    expect(find.text('Mã không đúng.'), findsOneWidget);
    await tester.enterText(find.byKey(const Key('code2fa')), '123456');
    await tester.tap(find.byKey(const Key('confirm2fa')));
    await tester.pumpAndSettle();
    expect(find.text('AAAA-1111'), findsOneWidget);
    await tester.tap(find.byKey(const Key('recoverySaved')));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('account')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Xác thực hai lớp'));
    await tester.pumpAndSettle();
    expect(find.text('Đang bật'), findsOneWidget);
    await tester.enterText(find.byKey(const Key('disablePassword')), 'sai');
    await tester.enterText(find.byKey(const Key('disableCode')), '654321');
    await tester.tap(find.byKey(const Key('disable2fa')));
    await tester.pumpAndSettle();
    expect(find.text('Mật khẩu hoặc mã xác thực không đúng.'), findsOneWidget);
    await tester.enterText(find.byKey(const Key('disablePassword')), 'mk');
    await tester.tap(find.byKey(const Key('disable2fa')));
    await tester.pumpAndSettle();
    expect(find.text('Chưa bật'), findsOneWidget);
  });

  testWidgets('vai trò bắt buộc 2FA: không có nút tắt', (tester) async {
    final f =
        server((path, _) => path == 'auth/2fa' ? json({'enabled': true, 'required': true, 'recoveryLeft': 3}) : null);
    final api = await signedIn(f.client);
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('account')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Xác thực hai lớp'));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('disable2fa')), findsNothing);
    expect(find.textContaining('bắt buộc'), findsWidgets);
  });

  testWidgets('tệp đính kèm: hiện danh sách, bấm tải rồi mở; không có tệp thì không hiện mục', (tester) async {
    final opened = <String>[];
    final f = server((path, _) {
      if (path == 'attachments') {
        return json([
          {'id': 5, 'name': 'bao-gia.pdf', 'size': 2048, 'note': 'Bản gốc', 'uploaded': '2026-12-01T08:00:00'}
        ]);
      }
      if (path == 'attachments/5/download') return http.Response.bytes([1, 2, 3], 200);
      return null;
    });
    final api = await signedIn(f.client);
    await tester.pumpWidget(MaterialApp(
        home: Scaffold(
            body: ListView(children: [
      AttachmentsSection(
          api: api,
          type: 'da',
          id: 1,
          opener: (name, bytes) async {
            opened.add('$name:${bytes.length}');
            return null;
          })
    ]))));
    await tester.pumpAndSettle();
    expect(find.text('Tệp đính kèm (1)'), findsOneWidget);
    expect(find.text('bao-gia.pdf'), findsOneWidget);
    expect(f.requests, contains('GET attachments?type=da&id=1'));
    await tester.tap(find.byKey(const Key('attachment5')));
    await tester.pumpAndSettle();
    expect(opened, ['bao-gia.pdf:3']);

    final empty = server((path, _) => path == 'attachments' ? json([]) : null);
    await tester.pumpWidget(MaterialApp(
        home: Scaffold(
            body: ListView(children: [
      AttachmentsSection(key: UniqueKey(), api: await signedIn(empty.client), type: 'pr', id: 1)
    ]))));
    await tester.pumpAndSettle();
    expect(find.textContaining('Tệp đính kèm'), findsNothing);
  });

  test('tải tệp lỗi thì báo rõ; kích thước hiển thị gọn', () async {
    final api = await signedIn(MockClient((_) async => http.Response('', 403)));
    await expectLater(api.download(1), throwsA(isA<ApiException>()));
    expect(sizeLabel(500), '1 KB');
    expect(sizeLabel(1536 * 1024), '1,5 MB');
  });
}
