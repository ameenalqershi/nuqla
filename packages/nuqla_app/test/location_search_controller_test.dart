import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/geography/application/location_search_controller.dart';

void main() {
  test('late search responses cannot replace a newer query', () async {
    final responses = <String, Completer<http.Response>>{};
    final controller = LocationSearchController(
      NuqlaClient(
        baseUri: Uri.parse('https://api.test'),
        accessToken: () async => 'test-access-token',
        transport: MockClient((request) {
          final query = jsonDecode(request.body)['query'] as String;
          return (responses[query] = Completer<http.Response>()).future;
        }),
      ),
    );
    addTearDown(controller.dispose);
    final old = controller.search('صنعاء');
    await Future<void>.delayed(Duration.zero);
    final latest = controller.search('عدن');
    await Future<void>.delayed(Duration.zero);
    responses['عدن']!.complete(
      http.Response('{"items":[],"nextCursor":"aden-next"}', 200),
    );
    await latest;
    responses['صنعاء']!.complete(
      http.Response('{"items":[],"nextCursor":"sanaa-next"}', 200),
    );
    await old;
    expect(controller.nextCursor, 'aden-next');
    expect(controller.busy, isFalse);
  });
}
