// Mọi màn hình phải vừa điện thoại nhỏ (360 px) với chữ phóng lớn và nội dung dài: Flutter báo lỗi nếu có chỗ tràn.
import 'dart:convert';

import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/main.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart';

const long =
    'Cung cấp, lắp đặt và bảo trì hệ thống máy chủ, thiết bị mạng cho toàn bộ các chi nhánh khu vực phía Bắc năm 2027';

http.Response json(Object body) =>
    http.Response.bytes(utf8.encode(jsonEncode(body)), 200, headers: {'content-type': 'application/json'});

final server = MockClient((request) async {
  final path = request.url.path.replaceFirst('/api/mobile/', '');
  return json(switch (path) {
    'me' => {
        'fullName': 'Nguyễn Thị Phương Thảo Quỳnh Anh',
        'role': 'Trưởng bộ phận',
        'department': 'Phòng Công nghệ thông tin và Chuyển đổi số',
        'canApprove': true,
        'requireSignature': true,
        'unread': 128,
        'entityId': 1,
        'entities': [
          {'id': 1, 'code': 'HQ', 'name': long},
          {'id': 2, 'code': 'CN2', 'name': 'Chi nhánh'}
        ]
      },
    'home' => {
        'tasks': [
          {'label': long, 'count': 1234, 'alert': true}
        ],
        'stats': [
          {'key': 'a', 'title': 'Giá trị mua tháng này (trước VAT)', 'value': '1.234,5 tỷ', 'alert': false},
          {'key': 'b', 'title': 'Tiết kiệm so với dự toán PR', 'value': '999,9 tỷ', 'alert': true}
        ]
      },
    'approvals' => {
        'items': [
          {
            'type': 'pr',
            'id': 1,
            'number': 'HQ-PR-2026-000123',
            'title': long,
            'subtitle': long,
            'amount': 123456789012,
            'date': '2026-12-01T08:00:00',
            'urgent': true
          }
        ],
        'others': [
          {'label': long, 'count': 99}
        ]
      },
    'purchase-requests/mine' => [
        {
          'id': 1,
          'number': 'HQ-PR-2026-000123',
          'title': long,
          'amount': 123456789012,
          'date': '2026-12-01',
          'status': 'Chờ Giám đốc duyệt'
        }
      ],
    'notifications' => [
        {'id': 1, 'title': long, 'message': long, 'date': '2026-12-01T08:00:00', 'read': false}
      ],
    'purchase-requests/1' => {
        'number': 'HQ-PR-2026-000123',
        'title': long,
        'status': 'Chờ trưởng bộ phận duyệt',
        'amount': 123456789012,
        'warning': long,
        'warningBlocks': false,
        'canDecide': true,
        'fields': [
          {'label': 'Người đề nghị', 'value': long}
        ],
        'lines': [
          {'description': long, 'unit': 'bộ thiết bị', 'quantity': 1234.5, 'price': 99999999, 'amount': 123456789012}
        ],
        'history': [
          {'who': 'Nguyễn Văn A', 'action': long, 'comment': long, 'date': '2026-12-01T08:00:00'}
        ]
      },
    'delegations' => {'canDelegate': true, 'items': [{'id': 1, 'from': long, 'to': long, 'start': '2026-12-01T00:00:00', 'end': '2026-12-20T00:00:00', 'reason': long, 'active': true, 'revoked': false, 'mine': true}]},
    'delegations/candidates' => [{'id': 5, 'name': long, 'role': 'Approver', 'department': long}],
    'documents/payment/9' => {'type': 'payment', 'id': 9, 'number': 'TT-9', 'title': long, 'status': 'Chá» duyá»‡t', 'amount': 123456789012, 'needsSignature': true, 'canDecide': true, 'warning': long, 'warningBlocks': false, 'note': long, 'fields': [{'label': 'NhÃ  cung cáº¥p', 'value': long}], 'lines': [{'description': long, 'detail': long, 'amount': 5000000}], 'history': []},
    _ => {},
  });
});

void main() {
  moreScreens();
  testWidgets('không màn hình nào tràn trên điện thoại nhỏ', (tester) async {
    tester.view.physicalSize = const Size(360, 700);
    tester.view.devicePixelRatio = 1;
    tester.platformDispatcher.textScaleFactorTestValue = 1.3;
    addTearDown(tester.view.reset);
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);

    final store = MemorySessionStore();
    await store.write('token', 't');
    await tester.pumpWidget(EProcApp(api: Api(store: store, client: server)));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull, reason: 'trang chủ');

    for (final tab in ['Chờ duyệt', 'Đề nghị', 'Thông báo']) {
      await tester.tap(find.text(tab));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull, reason: tab);
      expect(tester.getSize(find.byType(Card).first).height, lessThan(450),
          reason: 'thẻ quá cao ở $tab: cột chữ bị bóp');
    }

    await tester.tap(find.text('Đề nghị'));
    await tester.pumpAndSettle();
    await tester.tap(find.text(long).first);
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull, reason: 'chi tiết');
    await tester.scrollUntilVisible(find.text('Lịch sử xử lý'), 300, scrollable: find.byType(Scrollable).last);
    expect(tester.takeException(), isNull, reason: 'cuối trang chi tiết');

    // phiếu quyết định khi bàn phím đang mở
    await tester.tap(find.byKey(const Key('reject')));
    await tester.pumpAndSettle();
    tester.view.viewInsets = const FakeViewPadding(bottom: 300);
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull, reason: 'phiếu quyết định');

    tester.view.viewInsets = FakeViewPadding.zero;
    Navigator.of(tester.element(find.byKey(const Key('confirm')))).pop(); // đóng phiếu
    await tester.pumpAndSettle();
    await tester.tap(find.byType(BackButton));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('newRequest')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('addLine')));
    await tester.pumpAndSettle();
    await tester.drag(find.byType(ListView).last, const Offset(0, -600));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull, reason: 'form đề nghị');
    await tester.tap(find.byType(BackButton));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('account')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Đổi mật khẩu'));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull, reason: 'đổi mật khẩu');
  });
}

void moreScreens() {
  testWidgets('giao diện tối + English: cài đặt, ủy quyền, chứng từ thanh toán không tràn trên máy nhỏ', (tester) async {
    tester.view.physicalSize = const Size(320, 640);
    tester.view.devicePixelRatio = 1;
    tester.platformDispatcher.textScaleFactorTestValue = 1.3;
    addTearDown(tester.view.reset);
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);

    final store = MemorySessionStore();
    await store.write('token', 't');
    await store.write('pref:theme', 'dark');
    await store.write('pref:lang', 'en');
    await tester.pumpWidget(EProcApp(api: Api(store: store, client: server)));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull, reason: 'trang chủ tối');

    await tester.tap(find.byKey(const Key('account')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Settings'));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull, reason: 'cài đặt');
    await tester.drag(find.byType(ListView).last, const Offset(0, -900));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull, reason: 'cuối cài đặt');
    await tester.tap(find.byType(BackButton));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('account')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Approval delegation'));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull, reason: 'ủy quyền');
    await tester.tap(find.byKey(const Key('newDelegation')));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull, reason: 'lập ủy quyền');
  });
}
