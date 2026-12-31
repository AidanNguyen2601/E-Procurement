import 'dart:convert';

import 'package:eprocurement_mobile/alerts.dart';
import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/main.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';

http.Response json(Object body, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': 'application/json'});

class RecordedAlerts implements Alerts {
  final shown = <String>[];
  var started = 0;
  var stopped = 0;
  @override
  Future<void> start() async => started++;
  @override
  Future<void> stop() async => stopped++;
  @override
  Future<void> show(int id, String title, String? body, {String? payload}) async => shown.add(title);
  @override
  Stream<String> get taps => const Stream.empty();
  @override
  Future<String?> launchPayload() async => null;
}

Map<String, dynamic> note(int id, {bool read = false}) =>
    {'id': id, 'title': 'Thông báo $id', 'read': read, 'date': '2026-12-01T08:00:00'};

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

/// Máy chủ giả: [answer] trả null thì dùng câu trả lời mặc định.
MockClient fake(List<http.Request> seen, http.Response? Function(String path, Map<String, dynamic> body) answer) =>
    MockClient((request) async {
      seen.add(request);
      final path = request.url.path.replaceFirst('/api/mobile/', '');
      final body = request.body.isEmpty ? <String, dynamic>{} : jsonDecode(request.body) as Map<String, dynamic>;
      return answer(path, body) ??
          switch (path) {
            'me' => json(me),
            'home' => json({'tasks': [], 'stats': []}),
            'notifications' || 'purchase-requests/mine' => json([]),
            _ => json({'error': 'không có'}, 404),
          };
    });

Future<Api> signedIn(http.Client client) async {
  final store = MemorySessionStore();
  await store.write('token', 't');
  final api = Api(store: store, client: client);
  await api.restore();
  return api;
}

void main() {
  test('thông báo trên máy: không dội cái cũ, mỗi cái một lần, nhiều thì gộp, đăng xuất thì quên mốc', () async {
    var list = [note(1), note(2)];
    final api = await signedIn(MockClient((_) async => json(list)));
    final alerts = RecordedAlerts();
    final poller = NotificationPoller(api, alerts);

    expect(await poller.poll(), 0);
    expect(alerts.shown, isEmpty);

    list = [note(4, read: true), note(3), note(2), note(1)];
    expect(await poller.poll(), 1);
    expect(alerts.shown, ['Thông báo 3']);
    expect(await poller.poll(), 0);

    list = [for (var i = 5; i <= 12; i++) note(i)];
    alerts.shown.clear();
    expect(await poller.poll(), 8);
    expect(alerts.shown, ['eProcurement']);

    await api.forget();
    expect(await api.store.read(NotificationPoller.lastKey), isNull);
  });

  testWidgets('mở ứng dụng thì bật thông báo và hỏi lại mỗi phút', (tester) async {
    final seen = <http.Request>[];
    var list = [note(1)];
    final alerts = RecordedAlerts();
    final api = await signedIn(fake(seen, (path, _) => path == 'notifications' ? json(list) : null));
    await tester.pumpWidget(EProcApp(api: api, alerts: alerts));
    await tester.pumpAndSettle();
    expect(alerts.started, 1);

    list = [note(2), note(1)];
    await tester.pump(const Duration(seconds: 61));
    await tester.pumpAndSettle();
    expect(alerts.shown, ['Thông báo 2']);
  });

  testWidgets('lập đề nghị: gửi đúng dữ liệu; vượt ngân sách thì ở lại, lần sau sửa đúng bản đã lưu', (tester) async {
    final seen = <http.Request>[];
    var blocked = true;
    final api = await signedIn(fake(seen, (path, body) {
      if (path != 'purchase-requests') return null;
      final submitted = body['submit'] == true && !blocked;
      return json({'id': 55, 'submitted': submitted, 'message': submitted ? 'Đã gửi PR-55.' : 'Vượt ngân sách.'});
    }));
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Đề nghị'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('newRequest')));
    await tester.pumpAndSettle();

    await tester.enterText(find.byKey(const Key('prTitle')), 'Mua ghế');
    await tester.tap(find.byKey(const Key('addLine')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('lineName0')), 'Ghế xoay');
    await tester.enterText(find.byKey(const Key('lineQuantity0')), '2,5');
    await tester.enterText(find.byKey(const Key('linePrice0')), '1.200.000');
    await tester.pumpAndSettle();
    expect(find.text('= 3.000.000 đ'), findsOneWidget);

    await tester.tap(find.byKey(const Key('submitRequest')));
    await tester.pumpAndSettle();
    expect(find.text('Vượt ngân sách.'), findsOneWidget);
    var sent = jsonDecode(seen.lastWhere((r) => r.url.path.endsWith('purchase-requests')).body) as Map<String, dynamic>;
    expect(sent['id'], 0);
    expect(sent['lines'], [
      {'itemId': null, 'description': 'Ghế xoay', 'unit': '', 'quantity': 2.5, 'price': 1200000}
    ]);

    blocked = false;
    await tester.tap(find.byKey(const Key('submitRequest')));
    await tester.pumpAndSettle();
    sent = jsonDecode(seen.lastWhere((r) => r.method == 'POST').body) as Map<String, dynamic>;
    expect(sent['id'], 55);
    expect(find.text('Đã gửi PR-55.'), findsOneWidget);
    expect(find.byKey(const Key('prTitle')), findsNothing);
  });

  testWidgets('bị buộc đổi mật khẩu: đổi xong quay lại đăng nhập', (tester) async {
    final seen = <http.Request>[];
    final api = Api(
        store: MemorySessionStore(),
        client: fake(
            seen,
            (path, body) => switch (path) {
                  'auth/login' => json({'error': 'Bạn cần đổi mật khẩu trước khi tiếp tục.', 'mustChange': true}, 403),
                  'auth/password' => json({'message': 'ok'}),
                  _ => null,
                }));
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('username')), 'moi');
    await tester.enterText(find.byKey(const Key('password')), 'cu');
    await tester.tap(find.byKey(const Key('signIn')));
    await tester.pumpAndSettle();

    await tester.enterText(find.byKey(const Key('newPassword')), 'Moi!123456');
    await tester.enterText(find.byKey(const Key('repeatPassword')), 'khac');
    await tester.tap(find.byKey(const Key('changePassword')));
    await tester.pumpAndSettle();
    expect(find.text('Hai lần nhập mật khẩu mới chưa khớp.'), findsOneWidget);

    await tester.enterText(find.byKey(const Key('repeatPassword')), 'Moi!123456');
    await tester.tap(find.byKey(const Key('changePassword')));
    await tester.pumpAndSettle();
    expect(find.text('Đã đổi mật khẩu – đăng nhập bằng mật khẩu mới.'), findsOneWidget);
    final sent = jsonDecode(seen.last.body) as Map<String, dynamic>;
    expect(sent['currentPassword'], 'cu');
    expect(seen.last.headers.containsKey('Authorization'), isFalse);
  });

  testWidgets('hồ sơ đấu thầu: xem tóm tắt và trả lại qua đúng đường dẫn', (tester) async {
    final seen = <http.Request>[];
    final api = await signedIn(fake(
        seen,
        (path, body) => switch (path) {
              'approvals' => json({
                  'items': [
                    {
                      'type': 'tender-result',
                      'id': 9,
                      'number': 'GT-9',
                      'title': 'Gói máy chủ',
                      'subtitle': 'Kết quả đấu thầu',
                      'amount': 5000000,
                      'date': null
                    }
                  ],
                  'others': []
                }),
              'documents/tender-result/9' => json({
                  'number': 'GT-9',
                  'title': 'Gói máy chủ',
                  'status': 'Chờ duyệt',
                  'amount': null,
                  'note': 'Đây là bản tóm tắt.',
                  'fields': [],
                  'lines': [
                    {'description': 'Công ty A', 'detail': 'Đàm phán hạng 1: thành công', 'amount': 5000000}
                  ],
                  'history': [],
                  'canDecide': true,
                  'warningBlocks': true,
                  'warning': 'Chưa thẩm định.'
                }),
              'documents/tender-result/9/decision' => json({'message': 'Đã trả lại kết quả.'}),
              _ => null,
            }));
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Chờ duyệt'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Gói máy chủ'));
    await tester.pumpAndSettle();
    expect(find.text('Đây là bản tóm tắt.'), findsOneWidget);
    expect(find.text('Đàm phán hạng 1: thành công'), findsOneWidget);
    expect(find.text('5.000.000 đ'), findsOneWidget);
    expect(tester.widget<FilledButton>(find.byKey(const Key('approve'))).onPressed, isNull,
        reason: 'bị chặn thì không duyệt được');

    await tester.tap(find.byKey(const Key('reject')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('comment')), 'Bổ sung thẩm định');
    await tester.enterText(find.byKey(const Key('signPassword')), 'x');
    await tester.tap(find.byKey(const Key('confirm')));
    await tester.pumpAndSettle();
    expect(find.text('Đã trả lại kết quả.'), findsOneWidget);
    expect(seen.any((r) => r.url.path.endsWith('documents/tender-result/9/decision')), isTrue);
  });

  testWidgets('trên điện thoại: lịch tiếng Việt, huy hiệu rút gọn, bảng tìm hàng không lấn thanh trạng thái',
      (tester) async {
    tester.view.physicalSize = const Size(360, 700);
    tester.view.devicePixelRatio = 1;
    tester.view.padding = const FakeViewPadding(top: 40);
    tester.view.viewPadding = const FakeViewPadding(top: 40);
    addTearDown(tester.view.reset);
    final api = await signedIn(fake(
        [],
        (path, _) => switch (path) {
              'me' => json({...me, 'unread': 3897}),
              'items' => json([
                  {'id': 1, 'code': 'A', 'name': 'Mũ bảo hộ', 'unit': 'Cái', 'price': 1000}
                ]),
              _ => null,
            }));
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    expect(find.text('99+'), findsOneWidget);

    await tester.tap(find.text('Đề nghị'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('newRequest')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Ngày cần hàng'));
    await tester.pumpAndSettle();
    expect(find.text('Huỷ'), findsOneWidget);
    expect(find.text('Cancel'), findsNothing);
    await tester.tap(find.text('Huỷ'));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('addFromCatalog')));
    await tester.pumpAndSettle();
    tester.view.viewInsets = const FakeViewPadding(bottom: 320);
    await tester.pumpAndSettle();
    expect(tester.getTopLeft(find.byKey(const Key('itemSearch'))).dy, greaterThanOrEqualTo(40));
    expect(tester.takeException(), isNull);
  });

  testWidgets('lập đề nghị: nhập trường tùy biến theo định nghĩa của máy chủ và gửi kèm khi lưu', (tester) async {
    final seen = <http.Request>[];
    final api = await signedIn(fake(seen, (path, body) => switch (path) {
          'custom-fields/purchase-request' => json([
              {'id': 3, 'label': 'Mã dự án', 'type': 'text', 'required': true, 'options': [], 'section': 'Dự án', 'full': false},
              {'id': 4, 'label': 'Có trong kế hoạch năm', 'type': 'checkbox', 'required': false, 'options': [], 'section': 'Dự án', 'full': false},
              {'id': 5, 'label': 'Vốn đối ứng', 'type': 'number', 'required': false, 'options': [], 'section': null, 'full': false},
            ]),
          'purchase-requests' => json({'id': 56, 'submitted': false, 'message': 'Đã lưu nháp PR-56.'}),
          _ => null,
        }));
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Đề nghị'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('newRequest')));
    await tester.pumpAndSettle();
    expect(find.text('Dự án'), findsOneWidget);
    expect(find.text('Mã dự án *'), findsOneWidget);
    await tester.enterText(find.byKey(const Key('prTitle')), 'Mua máy chiếu');
    await tester.enterText(find.byKey(const Key('cf3')), ' DA-01 ');
    await tester.enterText(find.byKey(const Key('cf5')), '1500000,5');
    await tester.ensureVisible(find.byKey(const Key('cf4')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('cf4')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('saveDraft')));
    await tester.pumpAndSettle();
    final sent = jsonDecode(seen.lastWhere((r) => r.method == 'POST').body) as Map<String, dynamic>;
    expect(sent['customFields'], {'3': 'DA-01', '4': 'true', '5': '1500000.5'});
  });

  testWidgets('lập đề nghị: máy chủ không có trường tùy biến thì không gửi customFields', (tester) async {
    final seen = <http.Request>[];
    final api = await signedIn(fake(seen, (path, body) => path == 'purchase-requests' ? json({'id': 57, 'submitted': false, 'message': 'Đã lưu nháp.'}) : null));
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Đề nghị'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('newRequest')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('prTitle')), 'Mua bàn');
    await tester.tap(find.byKey(const Key('saveDraft')));
    await tester.pumpAndSettle();
    final sent = jsonDecode(seen.lastWhere((r) => r.method == 'POST').body) as Map<String, dynamic>;
    expect(sent.containsKey('customFields'), isFalse);
  });
}
