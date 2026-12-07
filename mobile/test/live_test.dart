// Chạy với hệ thống thật (có dữ liệu mẫu), chỉ đọc:  EPROC_URL=http://localhost:8110 flutter test test/live_test.dart
// Không đặt EPROC_URL thì bỏ qua.
import 'dart:io';

import 'package:eprocurement_mobile/api.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  final url = Platform.environment['EPROC_URL'];
  final skip = url == null ? 'chưa đặt EPROC_URL' : false;

  for (final user in ['director', 'approver', 'requester']) {
    test('hợp đồng dữ liệu với máy chủ: $user', () async {
      final api = Api(store: MemorySessionStore());
      await api.login(url!, user, 'Abc@123');

      final me = await api.object('me');
      expect(me['fullName'], isA<String>());
      expect(me['requireSignature'], isA<bool>());
      expect(me['unread'], isA<int>());
      expect(me['entities'], isNotEmpty);

      final home = await api.object('home');
      for (final t in (home['tasks'] as List).cast<Map<String, dynamic>>()) {
        expect(t['label'], isA<String>());
        expect(t['count'], isA<int>());
      }
      for (final s in (home['stats'] as List).cast<Map<String, dynamic>>()) {
        expect(s['title'], isA<String>());
        expect(s['value'], isA<String>());
      }

      final approvals = await api.object('approvals');
      final items = (approvals['items'] as List).cast<Map<String, dynamic>>();
      final mine = await api.list('purchase-requests/mine');
      final documents = [
        for (final i in items.take(6)) (i['type'] as String, i['id'] as int),
        for (final i in mine.take(2)) ('pr', i['id'] as int),
      ];
      for (final (type, id) in documents) {
        final doc = await api.object(Api.documentPath(type, id));
        expect(doc['number'], isA<String>());
        expect(doc['amount'], anyOf(isNull, isA<num>()));
        expect(doc['canDecide'], isA<bool>());
        for (final f in (doc['fields'] as List).cast<Map<String, dynamic>>()) {
          expect(f['label'], isA<String>());
          expect(f['value'], isA<String>());
        }
        for (final l in (doc['lines'] as List).cast<Map<String, dynamic>>()) {
          if (l['detail'] == null) expect(l['quantity'], isA<num>());
          if (l['detail'] == null) expect(l['price'], isA<num>());
          expect(l['amount'], anyOf(isNull, isA<num>()));
        }
        expect(doc['history'], isA<List<dynamic>>());
      }

      for (final i in await api.list('items?q=')) {
        expect(i['name'], isA<String>());
        expect(i['price'], isA<num>());
      }
      for (final n in await api.list('notifications')) {
        expect(n['title'], isA<String>());
        expect(n['read'], isA<bool>());
      }

      await api.logout();
      expect(api.signedIn, isFalse);
      stdout.writeln(
          '$user: ${items.length} chờ duyệt, ${mine.length} đề nghị của tôi, ${documents.length} chứng từ đã mở');
    }, skip: skip);
  }
}
