import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/support/application/support_ticket_reader.dart';

const first = '11111111-1111-4111-8111-111111111111';
const second = '22222222-2222-4222-8222-222222222222';
final now = DateTime.utc(2026, 12, 13);
Session session(String role, {List<String> permissions = const [], String actor = first}) =>
  Session(accessToken: 'test-access-token', refreshToken: 'test-refresh-token',
    expiresAt: now.add(const Duration(minutes: 15)), actorId: actor,
    role: role, permissions: permissions);
Ticket ticket(String id, {int version = 1}) => Ticket(
  id: id, subject: 'Support', status: 'open', category: 'general',
  messages: const [], version: version, referenceNumber: 'T-1', createdAt: now);
http.Response page(List<Ticket> items, {String? cursor}) =>
  http.Response(jsonEncode(TicketPage(items: items, nextCursor: cursor).toJson()), 200);
http.Response detail(Ticket value) => http.Response(jsonEncode(value.toJson()), 200);

SupportTicketReader reader(MockClient transport, StreamController<Session?> changes,
    {Session? initial}) => SupportTicketReader(
  NuqlaClient(baseUri: Uri.parse('https://api.test'),
    accessToken: () async => 'test-access-token', transport: transport),
  sessionChanges: changes.stream, initialSession: initial);

void main() {
  test('generated client pages and refreshes the requested ticket version', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    var calls = 0;
    final c = reader(MockClient((r) async {
      calls++;
      expect(r.method, 'GET');
      expect(r.headers['authorization'], 'Bearer test-access-token');
      if (calls == 3) {
        expect(r.url.path, '/api/v1/tickets/$first');
        return detail(ticket(first, version: 2));
      }
      expect(r.url.path, '/api/v1/tickets');
      expect(r.url.queryParameters['limit'], '25');
      return calls == 1 ? page([ticket(first)], cursor: 'next')
          : page([ticket(second)]);
    }), changes, initial: session('rider'));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    await c.load();
    expect(c.hasMore, isTrue);
    await c.load(more: true);
    expect(c.items.map((t) => t.id), [first, second]);
    await c.open(first);
    expect(c.selected!.version, 2);
    expect(c.items.first.version, 2);
    expect(calls, 3);
  });

  test('control list and detail permissions are independent', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    var calls = 0;
    final c = reader(MockClient((r) async {
      calls++;
      return r.url.path.endsWith(first) ? detail(ticket(first)) : page([ticket(first)]);
    }), changes);
    addTearDown(changes.close);
    addTearDown(c.dispose);
    await c.load();
    expect(calls, 0);
    changes.add(session('control', permissions: ['eng-02.listTickets']));
    await c.load();
    await c.open(first);
    expect(calls, 1);
    expect(c.selected, isNull);
    changes.add(session('control', permissions: ['eng-02.getTicket']));
    expect(c.items, isEmpty);
    await c.load();
    await c.open(first);
    expect(calls, 2);
    expect(c.selected!.id, first);
  });

  test('account switch discards late detail and synchronous logout blocks dispatch', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    final response = Completer<http.Response>();
    var calls = 0;
    final c = reader(MockClient((_) {
      calls++;
      return response.future;
    }), changes, initial: session('rider'));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    final old = c.open(first);
    await Future<void>.delayed(Duration.zero);
    changes.add(session('captain', actor: second));
    response.complete(detail(ticket(first)));
    await old;
    expect(c.selected, isNull);
    c.addListener(() { if (c.busy) c.bindSession(null); });
    await c.load();
    expect(calls, 1);
    expect(c.canList, isFalse);
  });

  test('wrong resource identity and duplicate page fail closed', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    var calls = 0;
    final c = reader(MockClient((r) async {
      calls++;
      if (r.url.path.endsWith(first)) return detail(ticket(second));
      return calls == 1 ? page([ticket(first)]) : page([ticket(first), ticket(first)]);
    }), changes, initial: session('rider'));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    await c.load();
    await c.open(first);
    expect(c.error, isNotNull);
    expect(c.selected, isNull);
    expect(c.items, isEmpty);
    await c.load();
    expect(c.error, isNotNull);
    expect(c.items, isEmpty);
  });

  test('stale detail version and revoked authorization erase cached tickets', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    var calls = 0;
    final c = reader(MockClient((r) async {
      calls++;
      if (calls == 1) return page([ticket(first, version: 2)]);
      if (calls == 2) return detail(ticket(first));
      return http.Response('unauthorized', 401);
    }), changes, initial: session('rider'));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    await c.load();
    await c.open(first);
    expect(c.selected, isNull);
    expect(c.items, isEmpty);
    expect(c.error, isNotNull);
    await c.load();
    expect(c.canList, isFalse);
    expect(c.canGet, isFalse);
    expect(c.items, isEmpty);
  });
}
