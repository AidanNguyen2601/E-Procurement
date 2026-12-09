import 'dart:convert';

import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/app_lock.dart';
import 'package:eprocurement_mobile/device_security.dart';
import 'package:eprocurement_mobile/screens/document.dart';
import 'package:eprocurement_mobile/screens/settings.dart';
import 'package:eprocurement_mobile/screens/tabs.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';

http.Response json(Object body, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': 'application/json'});

class FakeBiometrics implements Biometrics {
  FakeBiometrics({this.ok = true, this.present = true});
  bool ok;
  bool present;
  var asked = 0;
  @override
  Future<bool> available() async => present;
  @override
  Future<bool> confirm(String reason) async {
    asked++;
    return ok;
  }
}

Future<Api> signedIn(http.Client client, Biometrics bio, [MemorySessionStore? store]) async {
  store ??= MemorySessionStore();
  await store.write('token', 't');
  final api = Api(store: store, client: client, biometrics: bio);
  await api.restore();
  return api;
}

Map<String, dynamic> item(String type, int id, String number, {num? amount, String? title}) =>
    {'type': type, 'id': id, 'number': number, 'title': title ?? 'Hồ sơ $number', 'subtitle': 'phụ', 'amount': amount, 'date': '2026-12-0${id % 9 + 1}T08:00:00', 'urgent': false};

void main() {
  testWidgets('bật ký bằng vân tay: nhập mật khẩu một lần, máy cất khóa; ký duyệt chỉ gửi khóa, không gửi mật khẩu', (tester) async {
    final seen = <http.Request>[];
    final bio = FakeBiometrics();
    final client = MockClient((r) async {
      seen.add(r);
      final path = r.url.path.replaceFirst('/api/mobile/', '');
      if (path == 'auth/signing-key') return json({'key': 'khoa-thiet-bi'});
      if (path.endsWith('/decision')) return json({'message': 'Đã duyệt'});
      return json({'error': 'x'}, 404);
    });
    final store = MemorySessionStore();
    final api = await signedIn(client, bio, store);

    await tester.pumpWidget(MaterialApp(home: SettingsScreen(api: api)));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('signingSwitch')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('enrollPassword')), 'Abc@123');
    await tester.tap(find.byKey(const Key('enrollOk')));
    await tester.pumpAndSettle();
    expect(jsonDecode(seen.last.body)['password'], 'Abc@123');
    expect(await store.read('signKey'), 'khoa-thiet-bi');
    expect(await store.read('Abc@123'), isNull);

    // ký duyệt
    var result = '';
    await tester.pumpWidget(MaterialApp(
        home: Scaffold(
            body: DecisionSheet(
                api: api,
                approve: true,
                requireSignature: true,
                submit: (c, p, k) async {
                  result = await api.decide('pr', 1, approve: true, comment: c, password: p, signKey: k);
                  return result;
                }))));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('signPassword')), findsNothing, reason: 'có khóa thiết bị thì không đòi mật khẩu');
    await tester.tap(find.byKey(const Key('confirm')));
    await tester.pumpAndSettle();
    final decision = jsonDecode(seen.last.body) as Map<String, dynamic>;
    expect(decision['signKey'], 'khoa-thiet-bi');
    expect(decision['password'], '');
    expect(result, 'Đã duyệt');
  });

  testWidgets('khóa ký hết hiệu lực: bỏ khóa trên máy và quay lại nhập mật khẩu; không xác nhận được thì không gửi', (tester) async {
    final bio = FakeBiometrics(ok: false);
    var calls = 0;
    final client = MockClient((r) async {
      calls++;
      return json({'error': 'Khóa ký của thiết bị không còn hiệu lực – nhập mật khẩu để ký.'}, 400);
    });
    final store = MemorySessionStore();
    await store.write('signKey', 'cu');
    final api = await signedIn(client, bio, store);
    Future<void> open() async {
      await tester.pumpWidget(MaterialApp(
          home: Scaffold(
              body: DecisionSheet(
                  api: api,
                  approve: true,
                  requireSignature: true,
                  submit: (c, p, k) => api.decide('pr', 1, approve: true, comment: c, password: p, signKey: k)))));
      await tester.pumpAndSettle();
    }

    await open();
    await tester.tap(find.byKey(const Key('confirm')));
    await tester.pumpAndSettle();
    expect(find.text('Chưa xác nhận được vân tay / khuôn mặt.'), findsOneWidget);
    expect(calls, 0, reason: 'chưa xác nhận sinh trắc học thì không gọi máy chủ');

    bio.ok = true;
    await tester.tap(find.byKey(const Key('confirm')));
    await tester.pumpAndSettle();
    expect(calls, 1);
    expect(await store.read('signKey'), isNull);
    expect(find.byKey(const Key('signPassword')), findsOneWidget);
  });

  testWidgets('khóa ứng dụng: quay lại sau thời gian chờ thì che nội dung, xác nhận đúng mới mở', (tester) async {
    final bio = FakeBiometrics(ok: false);
    final api = await signedIn(MockClient((_) async => json({})), bio);
    await api.setLock(true);
    await tester.pumpWidget(MaterialApp(
        home: AppLock(api: api, grace: Duration.zero, child: const Scaffold(body: Text('NỘI DUNG')))));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('lockScreen')), findsOneWidget, reason: 'mở ứng dụng khi đang bật khóa: hỏi ngay');
    expect(find.text('Chưa xác nhận được. Thử lại hoặc đăng xuất.'), findsOneWidget);

    bio.ok = true;
    await tester.tap(find.byKey(const Key('unlock')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('lockScreen')), findsNothing);

    // rời đi rồi quay lại
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('lockScreen')), findsNothing, reason: 'unlock tự động đã chạy lại với sinh trắc học đúng');
    expect(bio.asked >= 3, isTrue);

    // tắt khóa thì không khóa nữa
    await api.setLock(false);
    bio.ok = false;
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('lockScreen')), findsNothing);
  });

  testWidgets('chờ duyệt: tìm kiếm, lọc theo nhóm, tải thêm, chọn nhiều và duyệt hàng loạt (một lần ký)', (tester) async {
    final seen = <http.Request>[];
    final bio = FakeBiometrics();
    final all = [
      item('pr', 1, 'PR-1', amount: 1000000),
      item('pr', 2, 'PR-2', amount: 2000000),
      item('payment', 3, 'TT-3', amount: 5000000, title: 'Công ty Alpha'),
      item('contract-amendment', 4, 'PL-4', amount: 100),
      item('plan', 5, 'KH-5'),
      item('po', 6, 'PO-6', amount: 300),
    ];
    final client = MockClient((r) async {
      seen.add(r);
      final path = r.url.path.replaceFirst('/api/mobile/', '');
      if (path == 'approvals') return json({'items': all, 'others': []});
      if (path == 'pr/1/decision' || path == 'purchase-requests/1/decision') return json({'message': 'ok'});
      if (path == 'documents/payment/3/decision') return json({'error': 'Hồ sơ này không còn chờ duyệt.'}, 409);
      return json({'error': 'x'}, 404);
    });
    final api = await signedIn(client, bio);
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: ApprovalsTab(api: api, requireSignature: false))));
    await tester.pumpAndSettle();
    expect(seen.first.url.query, 'take=30');
    expect(find.text('Hồ sơ PR-1'), findsOneWidget);

    await tester.enterText(find.byKey(const Key('feedSearch')), 'alpha');
    await tester.pumpAndSettle();
    expect(find.text('Công ty Alpha'), findsOneWidget);
    expect(find.text('Hồ sơ PR-1'), findsNothing);
    await tester.enterText(find.byKey(const Key('feedSearch')), '');
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('filter4'))); // Hợp đồng
    await tester.pumpAndSettle();
    expect(find.text('Hồ sơ PL-4'), findsOneWidget);
    expect(find.text('Hồ sơ PR-1'), findsNothing);
    await tester.tap(find.byKey(const Key('filter0')));
    await tester.pumpAndSettle();

    // chọn nhiều: nhấn giữ hai hồ sơ
    await tester.longPress(find.text('Hồ sơ PR-1'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Công ty Alpha'));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('bulkApprove')), findsOneWidget);
    expect(find.textContaining('Duyệt 2 hồ sơ'), findsOneWidget);
    await tester.tap(find.byKey(const Key('bulkApprove')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('confirm')));
    await tester.pumpAndSettle();
    final decisions = seen.where((r) => r.url.path.endsWith('/decision')).toList();
    expect(decisions.length, 2);
    expect(find.textContaining('Đã duyệt 1/2 hồ sơ'), findsOneWidget);
    expect(find.textContaining('TT-3'), findsWidgets);
  });

  testWidgets('danh sách đủ số dòng đã xin thì có nút Tải thêm và xin gấp đôi', (tester) async {
    final seen = <http.Request>[];
    final client = MockClient((r) async {
      seen.add(r);
      final take = int.parse(r.url.queryParameters['take']!);
      return json([for (var i = 0; i < take; i++) {'id': i + 1, 'title': 'TB $i', 'read': true, 'date': '2026-12-01T08:00:00'}]);
    });
    final api = await signedIn(client, FakeBiometrics());
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: NotificationsTab(api: api, requireSignature: false, onRead: () {}))));
    await tester.pumpAndSettle();
    expect(seen.last.url.queryParameters['take'], '30');
    await tester.scrollUntilVisible(find.byKey(const Key('loadMore')), 400, scrollable: find.byType(Scrollable).first);
    await tester.tap(find.byKey(const Key('loadMore')));
    await tester.pumpAndSettle();
    expect(seen.last.url.queryParameters['take'], '60');
  });
}
