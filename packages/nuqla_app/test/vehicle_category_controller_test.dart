import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/fleet/application/vehicle_category_controller.dart';

const first = VehicleCategory(id: '11111111-1111-4111-8111-111111111111',
    name: 'اقتصادي', seats: 4, enabled: true, version: 7);
const second = VehicleCategory(id: '22222222-2222-4222-8222-222222222222',
    name: 'عائلي', seats: 6, enabled: true, version: 2);
const disabled = VehicleCategory(id: '33333333-3333-4333-8333-333333333333',
    name: 'متوقف', seats: 4, enabled: false, version: 3);

Session session(String role, [List<String> permissions = const []]) => Session(
    accessToken: 'test-token', refreshToken: 'refresh-token',
    expiresAt: DateTime.utc(2027), actorId: '44444444-4444-4444-8444-444444444444',
    role: role, permissions: permissions);

http.Response page(List<VehicleCategory> items, {String? next}) => http.Response.bytes(
    utf8.encode(jsonEncode(VehicleCategoryPage(items: items, nextCursor: next).toJson())),
    200, headers: {'content-type': 'application/json; charset=utf-8'});

VehicleCategoryController buildController(StreamController<Session?> events,
    MockClient transport, Session? initial) => VehicleCategoryController(
    NuqlaClient(baseUri: Uri.parse('https://api.test'),
      accessToken: () async => 'test-token', transport: transport),
    sessionChanges: events.stream, initialSession: initial);

void main() {
  test('canonical GET, paging, explicit ID and exact version selection', () async {
    final events = StreamController<Session?>.broadcast();
    final requests = <Uri>[];
    final c = buildController(events, MockClient((r) async {
      expect(r.method, 'GET');
      expect(r.url.path, '/api/v1/vehicle-categories');
      expect(r.headers['authorization'], 'Bearer test-token');
      expect(r.url.queryParameters['limit'], '25');
      requests.add(r.url);
      return requests.length == 1 ? page([first], next: 'next') : page([second]);
    }), session('captain'));
    addTearDown(() async { c.dispose(); await events.close(); });
    await c.load();
    expect(c.items.single.name, 'اقتصادي');
    expect(c.selected, isNull);
    expect(c.hasMore, isTrue);
    expect(c.select('اقتصادي'), isFalse);
    expect(c.select(first.id), isTrue);
    expect(c.selected!.version, 7);
    await c.load(more: true);
    expect(requests.last.queryParameters['cursor'], 'next');
    expect(c.items.map((x) => x.id), [first.id, second.id]);
    expect(c.hasMore, isFalse);
    expect(c.select(second.id), isTrue);
    expect(c.selected!.version, 2);
  });

  test('control scope, disabled visibility, revocation and unavailable writes', () async {
    final events = StreamController<Session?>.broadcast();
    var calls = 0;
    final c = buildController(events, MockClient((r) async {
      expect(r.method, 'GET');
      calls++;
      return calls == 1 ? page([first, disabled]) : http.Response('denied', 403);
    }), session('control'));
    addTearDown(() async { c.dispose(); await events.close(); });
    await c.load();
    expect(calls, 0);
    events.add(session('control', ['cap-02.listCategories']));
    await Future<void>.delayed(Duration.zero);
    await c.load();
    expect(c.items.length, 2);
    expect(c.select(disabled.id), isTrue);
    await c.load();
    expect(c.canList, isFalse);
    expect(c.items, isEmpty);
    expect(c.selected, isNull);
    expect(c.error, isNotNull);
    await c.load();
    expect(calls, 2);
  });

  test('inconsistent pages fail closed, retry can show authoritative empty', () async {
    final events = StreamController<Session?>.broadcast();
    var calls = 0;
    final c = buildController(events, MockClient((_) async {
      calls++;
      if (calls == 1) return page([first], next: 'next');
      if (calls == 2) return page([first]);
      if (calls == 3) return page([disabled]);
      return page([]);
    }), session('rider'));
    addTearDown(() async { c.dispose(); await events.close(); });
    await c.load();
    expect(c.select(first.id), isTrue);
    await c.load(more: true);
    expect(c.error, isNotNull);
    expect(c.items, isEmpty);
    expect(c.selected, isNull);
    await c.load();
    expect(c.error, isNotNull);
    expect(c.items, isEmpty);
    await c.load();
    expect(c.empty, isTrue);
    expect(c.error, isNull);
  });

  test('synchronous session transition during selection cannot report success', () async {
    final events = StreamController<Session?>.broadcast();
    final c = buildController(events, MockClient((_) async => page([first])),
        session('captain'));
    addTearDown(() async { c.dispose(); await events.close(); });
    await c.load();
    c.addListener(() {
      if (c.selected != null) c.suspendSession();
    });
    expect(c.select(first.id), isFalse);
    expect(c.canList, isFalse);
    expect(c.selected, isNull);
    expect(c.items, isEmpty);
  });

  test('queued old auth event and delayed response cannot restore data after suspend', () async {
    final events = StreamController<Session?>.broadcast();
    final pending = Completer<http.Response>();
    var calls = 0;
    final c = buildController(events, MockClient((_) {
      calls++;
      return calls == 1 ? pending.future : Future.value(page([second]));
    }), session('captain'));
    addTearDown(() async { c.dispose(); await events.close(); });
    final loading = c.load();
    await Future<void>.delayed(Duration.zero);
    events.add(session('captain'));
    c.suspendSession();
    c.resumeSession(session('rider'));
    await Future<void>.delayed(Duration.zero);
    pending.complete(page([first]));
    await loading;
    expect(c.items, isEmpty);
    expect(c.selected, isNull);
    expect(c.busy, isFalse);
    await c.load();
    expect(c.items.single.id, second.id);
    c.suspendSession();
    expect(c.canList, isFalse);
    expect(c.items, isEmpty);
    await c.load();
    expect(calls, 2);
  });
}
