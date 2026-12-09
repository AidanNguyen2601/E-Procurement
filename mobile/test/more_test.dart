import 'dart:convert';

import 'package:eprocurement_mobile/alerts.dart';
import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/screens/delegation.dart';
import 'package:eprocurement_mobile/screens/document.dart';
import 'package:eprocurement_mobile/screens/settings.dart';
import 'package:eprocurement_mobile/share.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';

http.Response json(Object body, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': 'application/json'});

class Shown implements Alerts {
  final shown = <String>[];
  @override
  Future<void> start() async {}
  @override
  Future<void> stop() async {}
  @override
  Future<void> show(int id, String title, String? body, {String? payload}) async => shown.add('$title|$payload');
  @override
  Stream<String> get taps => const Stream.empty();
  @override
  Future<String?> launchPayload() async => null;
}

class RecordedSharer implements Sharer {
  String? last;
  @override
  Future<void> text(String text, {String? subject}) async => last = text;
}

Future<Api> signedIn(http.Client client) async {
  final store = MemorySessionStore();
  await store.write('token', 't');
  final api = Api(store: store, client: client);
  await api.restore();
  return api;
}

void main() {
  test('tùy chọn thông báo: tắt theo nhóm và giờ yên lặng chỉ ẩn thông báo trên máy', () async {
    var list = [
      {'id': 1, 'title': 'cũ', 'read': true, 'date': '2026-12-01T08:00:00'}
    ];
    final api = await signedIn(MockClient((_) async => json(list)));
    final alerts = Shown();
    final poller = NotificationPoller(api, alerts);
    await poller.poll(); // ghi mốc

    await const NotificationPrefs(muted: {'Tài chính'}).save(api);
    list = [
      {'id': 2, 'title': 'Thanh toán', 'type': 'payment', 'documentId': 9, 'read': false, 'date': '2026-12-01T09:00:00'},
      {'id': 3, 'title': 'Đề nghị', 'type': 'pr', 'documentId': 4, 'read': false, 'date': '2026-12-01T09:00:00'},
      ...list
    ];
    expect(await poller.poll(), 2, reason: 'vẫn tính là thông báo mới (huy hiệu trong ứng dụng)');
    expect(alerts.shown, ['Đề nghị|pr:4'], reason: 'nhóm Tài chính bị tắt nên không hiện trên máy');

    // giờ yên lặng phủ cả ngày: không hiện gì
    await const NotificationPrefs(quietFrom: 0, quietTo: 24 * 60).save(api);
    alerts.shown.clear();
    list = [
      {'id': 4, 'title': 'Đề nghị khác', 'type': 'pr', 'documentId': 5, 'read': false, 'date': '2026-12-01T10:00:00'},
      ...list
    ];
    await poller.poll();
    expect(alerts.shown, isEmpty);

    const q = NotificationPrefs(quietFrom: 22 * 60, quietTo: 6 * 60);
    expect(q.inQuietHours(DateTime(2026, 12, 1, 23, 30)), isTrue);
    expect(q.inQuietHours(DateTime(2026, 12, 2, 5, 59)), isTrue);
    expect(q.inQuietHours(DateTime(2026, 12, 2, 6, 0)), isFalse);
    expect(q.inQuietHours(DateTime(2026, 12, 2, 12, 0)), isFalse);
  });

  testWidgets('cài đặt thông báo: tắt nhóm được lưu trên máy', (tester) async {
    final api = await signedIn(MockClient((_) async => json({})));
    await tester.pumpWidget(MaterialApp(home: SettingsScreen(api: api)));
    await tester.pumpAndSettle();
    await tester.scrollUntilVisible(find.byKey(const Key('notify-Hợp đồng')), 300);
    await tester.ensureVisible(find.byKey(const Key('notify-Hợp đồng')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('notify-Hợp đồng')));
    await tester.pumpAndSettle();
    expect((await NotificationPrefs.load(api)).muted, {'Hợp đồng'});
  });

  testWidgets('chia sẻ chứng từ: tên, số tiền, trạng thái và liên kết web; không kèm chi tiết', (tester) async {
    final client = MockClient((_) async => json({
          'number': 'TT-1', 'title': 'Công ty Alpha', 'amount': 5000000, 'status': 'Chờ duyệt', 'fields': [], 'lines': [], 'history': [],
          'canDecide': false, 'note': 'ghi chú'
        }));
    final api = await signedIn(client);
    api.server = 'https://mua-sam.example.vn';
    final sharer = RecordedSharer();
    await tester.pumpWidget(MaterialApp(
        home: DocumentScreen(api: api, type: 'payment', id: 9, requireSignature: true, sharer: sharer)));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('share')));
    await tester.pump();
    expect(sharer.last, contains('TT-1'));
    expect(sharer.last, contains('Công ty Alpha'));
    expect(sharer.last, contains('Chờ duyệt'));
    expect(sharer.last, endsWith('https://mua-sam.example.vn/Payments/Details/9'));
    expect(sharer.last, isNot(contains('ghi chú')));
    expect(webPath('contract-price', 3), '/Approvals');
  });

  testWidgets('ủy quyền duyệt: xem, lập mới (máy chủ kiểm quy tắc), thu hồi', (tester) async {
    final seen = <http.Request>[];
    var items = <Map<String, dynamic>>[];
    final client = MockClient((r) async {
      seen.add(r);
      final path = r.url.path.replaceFirst('/api/mobile/', '');
      if (path == 'delegations' && r.method == 'GET') return json({'canDelegate': true, 'items': items});
      if (path == 'delegations/candidates') {
        return json([
          {'id': 5, 'name': 'Trần Văn B', 'role': 'Approver', 'department': 'CNTT'}
        ]);
      }
      if (path == 'delegations' && r.method == 'POST') {
        final b = jsonDecode(r.body) as Map<String, dynamic>;
        if ((b['reason'] as String).isEmpty) return json({'error': 'Nhập lý do ủy quyền.'}, 400);
        items = [
          {'id': 11, 'from': 'Tôi', 'to': 'Trần Văn B', 'start': '2026-12-10T00:00:00', 'end': '2026-12-17T00:00:00', 'reason': b['reason'], 'active': true, 'revoked': false, 'mine': true}
        ];
        return json({'message': 'Đã ủy quyền cho Trần Văn B.'});
      }
      if (path == 'delegations/11/revoke') {
        items = [for (final i in items) {...i, 'revoked': true, 'active': false}];
        return json({'message': 'ok'});
      }
      return json({'error': 'x'}, 404);
    });
    final api = await signedIn(client);
    await tester.pumpWidget(MaterialApp(home: DelegationScreen(api: api)));
    await tester.pumpAndSettle();
    expect(find.text('Chưa có ủy quyền nào.'), findsOneWidget);

    await tester.tap(find.byKey(const Key('newDelegation')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('delegate')));
    await tester.pumpAndSettle();
    await tester.tap(find.textContaining('Trần Văn B').last);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('delegateSubmit')));
    await tester.pumpAndSettle();
    expect(find.text('Nhập lý do ủy quyền.'), findsOneWidget, reason: 'lỗi của máy chủ hiện ngay trong hộp thoại');

    await tester.enterText(find.byKey(const Key('delegateReason')), 'Đi công tác');
    await tester.tap(find.byKey(const Key('delegateSubmit')));
    await tester.pumpAndSettle();
    final post = seen.lastWhere((r) => r.method == 'POST');
    expect(jsonDecode(post.body)['toUserId'], 5);
    expect(find.text('Bạn → Trần Văn B'), findsOneWidget);

    await tester.tap(find.byKey(const Key('revoke11')));
    await tester.pumpAndSettle();
    expect(find.text('Đã thu hồi'), findsOneWidget);
  });
}
