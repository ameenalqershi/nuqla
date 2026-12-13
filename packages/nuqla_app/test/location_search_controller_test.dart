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

  test('clearing a query invalidates a pending response and resets results', () async {
    final pending = Completer<http.Response>();
    final controller = makeController((_) => pending.future);
    addTearDown(controller.dispose);
    final old = controller.search('صنعاء');
    await Future<void>.delayed(Duration.zero);
    await controller.search(' ');
    expect(controller.busy, isFalse);
    expect(controller.searched, isFalse);
    pending.complete(page(['1'], 'old-cursor'));
    await old;
    expect(controller.items, isEmpty);
    expect(controller.nextCursor, isNull);
    expect(controller.error, isNull);
  });

  test('pagination never switches query; duplicate IDs do not duplicate rows', () async {
    final requests = <http.Request>[];
    final controller = makeController((request) async {
      requests.add(request);
      return requests.length == 1 ? page(['1'], 'next') : page(['1','2'], null);
    });
    addTearDown(controller.dispose);
    await controller.search('صنعاء');
    await controller.search('عدن', more: true);
    expect(requests, hasLength(1));
    expect(controller.nextCursor, 'next');
    await controller.search('صنعاء', more: true);
    expect(requests, hasLength(2));
    expect(requests.last.url.queryParameters['cursor'], 'next');
    expect(controller.items.map((item) => item.id), [id('1'), id('2')]);
    expect(controller.nextCursor, isNull);
  });

  test('cyclic cursors stop pagination without replacing good results', () async {
    var calls = 0;
    final controller = makeController((_) async {
      calls++;
      if (calls == 1) return page(['1'], 'a');
      if (calls == 2) return page(['2'], 'b');
      return page(['3'], 'a');
    });
    addTearDown(controller.dispose);
    await controller.search('عدن');
    await controller.search('عدن', more: true);
    await controller.search('عدن', more: true);
    expect(controller.error, isNotNull);
    expect(controller.items.map((item) => item.id), [id('1'), id('2')]);
    expect(controller.nextCursor, isNull);
    expect(controller.busy, isFalse);
    await controller.search('عدن', more: true);
    expect(calls, 3);
  });

  test('new query resets prior success and failed page remains retryable', () async {
    var calls = 0;
    final controller = makeController((_) async {
      calls++;
      if (calls == 1) return page(['1'], 'next');
      if (calls == 2) return http.Response('{"title":"Unavailable","status":503}',503);
      if (calls == 3) return page(['2'], null);
      return http.Response('{"title":"Unavailable","status":503}',503);
    });
    addTearDown(controller.dispose);
    await controller.search('عدن');
    await controller.search('عدن', more: true);
    expect(controller.items.single.id, id('1'));
    expect(controller.nextCursor, 'next');
    expect(controller.error, isNotNull);
    await controller.search('عدن', more: true);
    expect(controller.items, hasLength(2));
    expect(controller.error, isNull);
    await controller.search('صنعاء');
    expect(controller.searched, isFalse);
    expect(controller.items, isEmpty);
    expect(controller.error, isNotNull);
  });
}

String id(String suffix) => '12345678-1234-4234-8234-123456789ab$suffix';
http.Response page(List<String> ids, String? cursor) => http.Response(
  jsonEncode({
    'items': ids.map((suffix) => {
      'id': id(suffix),
      'label': 'Place',
      'formattedAddress': 'Test address',
      'point': {'latitude': 15.3, 'longitude': 44.2},
    }).toList(),
    if (cursor != null) 'nextCursor': cursor,
  }), 200,
);

LocationSearchController makeController(
  Future<http.Response> Function(http.Request) handler,
) => LocationSearchController(NuqlaClient(
  baseUri: Uri.parse('https://api.test'),
  accessToken: () async => 'test-access-token',
  transport: MockClient(handler),
));
