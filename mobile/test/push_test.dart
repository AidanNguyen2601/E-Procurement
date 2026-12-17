import 'dart:convert';

import 'package:eprocurement_mobile/api.dart';
import 'package:eprocurement_mobile/push.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

void main() {
  Future<(Api, List<String>)> setup(Map<String, dynamic> config) async {
    final calls = <String>[];
    final store = MemorySessionStore();
    await store.write('token', 't');
    final api = Api(
        store: store,
        client: MockClient((req) async {
          final path = req.url.path.replaceFirst('/api/mobile/', '');
          calls.add('${req.method} $path ${req.body}');
          return http.Response(jsonEncode(path == 'push/config' ? config : {}), 200, headers: {'content-type': 'application/json'});
        }));
    await api.restore();
    return (api, calls);
  }

  test('máy chủ bật thông báo đẩy: gửi mã thiết bị lên', () async {
    final (api, calls) = await setup({'enabled': true, 'apiKey': 'k', 'appId': 'a', 'senderId': 's', 'projectId': 'p'});
    expect(await registerPush(api, (_) async => "ma-thiet-bi"), isTrue);
    expect(calls.last, "POST push/token {\"token\":\"ma-thiet-bi\"}");
    expect(await api.store.read(pushConfigKey), contains("\"projectId\":\"p\""));
  });

  test('máy chủ tắt: không khởi tạo gì', () async {
    final (api, calls) = await setup({'enabled': false});
    var asked = false;
    await registerPush(api, (_) async {
      asked = true;
      return 'x';
    });
    expect(asked, isFalse);
    expect(calls, hasLength(1));
  });

  test('lấy mã thiết bị lỗi thì bỏ qua', () async {
    final (api, calls) = await setup({'enabled': true});
    await registerPush(api, (_) async => throw StateError('không có dịch vụ Google'));
    expect(calls, hasLength(1));
  });
}
