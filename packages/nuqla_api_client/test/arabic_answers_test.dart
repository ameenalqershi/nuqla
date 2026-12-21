import 'dart:convert';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:test/test.dart';

/// The server names no charset on its problem answers. JSON is UTF-8 whatever the
/// content type says, so an Arabic refusal reaches the person as written.
void main() {
  const title = 'لدى العميل رحلة أو طلب جارٍ. ألغه أو انتظر انتهاءه ثم علّق الحساب';
  NuqlaClient client(int status, Map<String, dynamic> body, String type) => NuqlaClient(
      baseUri: Uri.parse('https://example.invalid'),
      accessToken: () async => 'token',
      transport: MockClient((_) async => http.Response.bytes(utf8.encode(jsonEncode(body)), status, headers: {'content-type': type})));

  test('a refusal without a charset keeps its Arabic title', () async {
    final api = client(409, {'type': 'https://httpstatuses.com/409', 'title': title, 'status': 409, 'code': 'state_conflict', 'traceId': 't'},
        'application/problem+json');
    await expectLater(api.getRider(id: '00000000-0000-4000-8000-000000000001'),
        throwsA(isA<ApiException>().having((e) => e.problem?.title, 'title', title)));
  });
}
