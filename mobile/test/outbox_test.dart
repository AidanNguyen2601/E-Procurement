import 'dart:convert';

import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/gs1.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

void main() {
  group('hàng chờ gửi khi mất mạng', () {
    late bool online;
    late List<(String, String?)> sent;
    late int status;

    Future<Api> setup() async {
      online = false;
      sent = [];
      status = 200;
      final store = MemorySessionStore();
      await store.write('token', 't');
      final api = Api(
          store: store,
          client: MockClient((req) async {
            if (!online) throw http.ClientException('mất mạng');
            sent.add((req.url.path, req.headers['Idempotency-Key']));
            return http.Response.bytes(utf8.encode(jsonEncode(status == 200 ? {'message': 'ok'} : {'error': 'Đã có người xử lý'})), status,
                headers: {'content-type': 'application/json'});
          }));
      await api.restore();
      return api;
    }

    test('mất mạng: giữ lại; có mạng: gửi đúng thứ tự, cùng mã định danh', () async {
      final api = await setup();
      expect(await api.submit('transfers', {'a': 1}, label: 'Chuyển kho'), isNull);
      expect(await api.submit('stock-requests', {'b': 2}, label: 'Cấp phát'), isNull);
      expect(api.outboxCount.value, 2);
      final keys = (await api.outbox()).map((i) => i['key']).toList();

      expect(await api.flushOutbox(), 0);   // vẫn mất mạng: giữ nguyên
      expect(api.outboxCount.value, 2);

      online = true;
      expect(await api.flushOutbox(), 2);
      expect(sent.map((s) => s.$1), ['/api/mobile/transfers', '/api/mobile/stock-requests']);
      expect(sent.map((s) => s.$2), keys);
      expect(api.outboxCount.value, 0);
    });

    test('máy chủ từ chối khi gửi lại: chuyển sang danh sách lỗi kèm lý do; đăng xuất không gửi dưới tài khoản khác', () async {
      final api = await setup();
      await api.submit('stock-requests/3/issue', {'lines': []}, label: 'Xuất kho XK-3');
      online = true;
      status = 409;
      await api.flushOutbox();
      expect(api.outboxCount.value, 0);
      final failed = await api.failedOutbox();
      expect(failed.single['error'], 'Đã có người xử lý');
      expect(api.outboxFailed.value, 1);

      online = false;
      await api.submit('transfers', {}, label: 'Chuyển kho');
      await api.forget();
      expect(api.outboxCount.value, 0);
      expect(api.outboxFailed.value, 2);
    });

    test('có mạng: gửi ngay, không vào hàng chờ', () async {
      final api = await setup();
      online = true;
      expect((await api.submit('transfers', {}, label: 'x'))!['message'], 'ok');
      expect(sent.single.$2, isNotNull);
      expect(api.outboxCount.value, 0);
    });
  });

  group('mã GS1', () {
    test('dạng máy quét (ký tự GS) và dạng có ngoặc', () {
      final a = Gs1.parse(']C1010893456789012417270131101A23\u001d21SN9');
      expect((a!.gtin, a.lot, a.expiry, a.serial), ('08934567890124', '1A23', DateTime(2027, 1, 31), 'SN9'));
      final b = Gs1.parse('(01)08934567890124(17)270200(10)L-7');
      expect((b!.lot, b.expiry), ('L-7', DateTime(2027, 2, 28)));   // ngày 00 = cuối tháng
      expect(Gs1.parse('8934567890124'), isNull);                    // EAN-13 thường
      expect(Gs1.parse('VT01'), isNull);
    });

    test('GTIN-14 khớp mã vạch EAN-13 của mặt hàng', () {
      expect(codeMatches('(01)08934567890124(10)A', barcode: '8934567890124'), isTrue);
      expect(codeMatches('(01)08934567890125(10)A', barcode: '8934567890124'), isFalse);
      expect(codeMatches('vt01', itemCode: 'VT01'), isTrue);
    });
  });
}
