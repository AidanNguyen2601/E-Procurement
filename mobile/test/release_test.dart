import 'dart:convert';

import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/l10n.dart';
import 'package:eprocurement_mobile/main.dart';
import 'package:eprocurement_mobile/theme.dart';
import 'package:eprocurement_mobile/version.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';

http.Response json(Object body, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': 'application/json'});

void main() {
  test('so sánh phiên bản', () {
    expect(versionLess('0.2.0', '0.10.0'), isTrue);
    expect(versionLess('1.0', '1.0.1'), isTrue);
    expect(versionLess('1.2.3+4', '1.2.3'), isFalse);
    expect(versionLess('2.0.0', '1.9.9'), isFalse);
    expect(const VersionStatus(min: '99.0.0').mustUpdate, isTrue);
    expect(const VersionStatus(min: '0.0.0', latest: '99.0.0').mustUpdate, isFalse);
    expect(const VersionStatus(min: '0.0.0', latest: '99.0.0').canUpdate, isTrue);
    expect(const VersionStatus().canUpdate, isFalse);
  });

  testWidgets('máy chủ đòi phiên bản cao hơn: chặn dùng; bản mới hơn: chỉ nhắc và ẩn được', (tester) async {
    var min = '99.0.0';
    var latest = '99.0.0';
    final client = MockClient((r) async {
      final path = r.url.path.replaceFirst('/api/mobile/', '');
      if (path == 'version') return json({'min': min, 'latest': latest, 'url': 'https://x.example/app.apk'});
      return json({'error': 'x'}, 404);
    });
    final store = MemorySessionStore();
    await store.write('token', 't');
    final api = Api(store: store, client: client);
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    expect(find.text('Cần cập nhật ứng dụng'), findsOneWidget);
    expect(find.textContaining('https://x.example/app.apk'), findsOneWidget);

    min = '0.0.0';
    await tester.tap(find.byKey(const Key('recheck')));
    await tester.pumpAndSettle();
    expect(find.text('Cần cập nhật ứng dụng'), findsNothing);
    expect(find.textContaining('mới hơn'), findsOneWidget);
    await tester.tap(find.byKey(const Key('hideUpdate')));
    await tester.pumpAndSettle();
    expect(find.textContaining('mới hơn'), findsNothing);
  });

  darkTests();
  languageTests();
  layoutTests();
  test('báo lỗi: gửi lỗi lạ một lần, bỏ qua lỗi API / mạng, không gửi khi chưa đăng nhập', () async {
    final sent = <Map<String, dynamic>>[];
    final client = MockClient((r) async {
      if (r.url.path.endsWith('/errors')) sent.add(jsonDecode(r.body) as Map<String, dynamic>);
      return json({});
    });
    final store = MemorySessionStore();
    final api = Api(store: store, client: client);
    await api.reportError(StateError('x'), null);
    expect(sent, isEmpty, reason: 'chưa đăng nhập');

    await store.write('token', 't');
    await api.restore();
    await api.reportError(StateError('hỏng thật'), StackTrace.current);
    await api.reportError(StateError('hỏng thật'), StackTrace.current);
    await api.reportError(ApiException(0, 'mất mạng'), null);
    expect(sent.length, 1);
    expect(sent.single['message'], contains('hỏng thật'));
    expect(sent.single['version'], appVersion);
    expect((sent.single['stack'] as String).isNotEmpty, isTrue);
  });
}

void darkTests() {
  testWidgets('giao diện tối: theo lựa chọn của người dùng, đổi được ngay và nhớ trên máy', (tester) async {
    final client = MockClient((r) async {
      final path = r.url.path.replaceFirst('/api/mobile/', '');
      return switch (path) {
        'version' => json({'min': '0.0.0'}),
        'me' => json({
            'username': 'u', 'fullName': 'Người Dùng', 'role': 'Giám đốc', 'department': 'BGĐ', 'canApprove': true,
            'requireSignature': true, 'unread': 0, 'entityId': 1, 'entities': [{'id': 1, 'code': 'HQ', 'name': 'HQ'}]
          }),
        'home' => json({'tasks': [{'label': 'Việc', 'count': 2, 'alert': false}], 'stats': []}),
        _ => json({'error': 'x'}, 404),
      };
    });
    final store = MemorySessionStore();
    await store.write('token', 't');
    await store.write('pref:theme', 'dark');
    final api = Api(store: store, client: client);
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    expect(AppColors.dark, isTrue);
    expect(tester.widget<Scaffold>(find.byType(Scaffold).first).backgroundColor ?? Theme.of(tester.element(find.byType(Scaffold).first)).scaffoldBackgroundColor,
        Palette.dark.background);
    expect(find.text('Việc'), findsOneWidget);

    await api.setTheme('light');
    await tester.pumpAndSettle();
    expect(AppColors.dark, isFalse);
    expect(await store.read('pref:theme'), 'light');
    await api.setTheme('system');
    expect(await store.read('pref:theme'), isNull);
  });
}

void languageTests() {
  test('tr: dịch chữ cố định và câu có số; không có bản dịch thì giữ nguyên; tiếng Việt thì không đổi', () {
    Lang.en = false;
    expect(tr('Chờ duyệt'), 'Chờ duyệt');
    Lang.en = true;
    expect(tr('Chờ duyệt'), 'Pending');
    expect(tr('Duyệt 3 hồ sơ · 1.000 đ'), 'Approve 3 documents · 1.000 đ');
    expect(tr('Đã duyệt 1/2 hồ sơ. Chưa duyệt được: TT-3: lỗi'), 'Approved 1/2 documents. Could not approve: TT-3: lỗi');
    expect(tr('Đã sao chép khóa.'), 'Copied key.');
    expect(tr('Tên người dùng tự nhập'), 'Tên người dùng tự nhập');
    Lang.en = false;
  });

  testWidgets('đổi sang English: chữ của ứng dụng đổi ngay, gửi Accept-Language, nhớ trên máy', (tester) async {
    final languages = <String?>[];
    final client = MockClient((r) async {
      languages.add(r.headers['Accept-Language']);
      final path = r.url.path.replaceFirst('/api/mobile/', '');
      return switch (path) {
        'version' => json({'min': '0.0.0'}),
        'me' => json({
            'username': 'u', 'fullName': 'Người Dùng', 'role': 'Giám đốc', 'department': 'BGĐ', 'canApprove': true,
            'requireSignature': true, 'unread': 0, 'entityId': 1, 'entities': [{'id': 1, 'code': 'HQ', 'name': 'HQ'}]
          }),
        'home' => json({'tasks': [], 'stats': []}),
        _ => json({'error': 'x'}, 404),
      };
    });
    final store = MemorySessionStore();
    await store.write('token', 't');
    final api = Api(store: store, client: client);
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    expect(find.text('Chờ duyệt'), findsWidgets);

    await api.setLanguage('en');
    await tester.pumpAndSettle();
    expect(find.text('Pending'), findsWidgets);
    expect(find.text('Chờ duyệt'), findsNothing);
    expect(await store.read('pref:lang'), 'en');
    await api.markRead(0).catchError((_) {});
    expect(languages.last, 'en');

    // khởi động lại ứng dụng: nhớ ngôn ngữ
    final again = Api(store: store, client: client);
    await again.restore();
    expect(again.language.value, 'en');
    await again.setLanguage('vi');
    expect(await store.read('pref:lang'), isNull);
  });
}

void layoutTests() {
  testWidgets('máy tính bảng / màn hình ngang: thanh điều hướng dọc; điện thoại dọc: thanh dưới', (tester) async {
    final client = MockClient((r) async {
      final path = r.url.path.replaceFirst('/api/mobile/', '');
      return switch (path) {
        'version' => json({'min': '0.0.0'}),
        'me' => json({
            'username': 'u', 'fullName': 'Người Dùng', 'role': 'Giám đốc', 'department': 'BGĐ', 'canApprove': true,
            'requireSignature': true, 'unread': 3, 'entityId': 1, 'entities': [{'id': 1, 'code': 'HQ', 'name': 'HQ'}]
          }),
        'home' => json({'tasks': [], 'stats': []}),
        _ => json({'error': 'x'}, 404),
      };
    });
    final store = MemorySessionStore();
    await store.write('token', 't');
    final api = Api(store: store, client: client);

    tester.view.physicalSize = const Size(1280, 800);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(EProcApp(api: api));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('rail')), findsOneWidget);
    expect(find.byType(NavigationBar), findsNothing);
    expect(tester.takeException(), isNull);

    tester.view.physicalSize = const Size(400, 800);
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('rail')), findsNothing);
    expect(find.byType(NavigationBar), findsOneWidget);
    expect(tester.takeException(), isNull);
  });
}
