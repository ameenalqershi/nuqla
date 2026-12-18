import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/support/application/support_ticket_commands.dart';

const actor = '11111111-1111-4111-8111-111111111111';
const ticketId = '22222222-2222-4222-8222-222222222222';
const messageId = '33333333-3333-4333-8333-333333333333';
const attachment = '44444444-4444-4444-8444-444444444444';
final now = DateTime.utc(2026, 12, 13);
Session session(String role, {List<String> permissions = const [], String token = 'old-token'}) =>
    Session(accessToken: token, refreshToken: 'refresh-token', actorId: actor,
      role: role, permissions: permissions, expiresAt: now.add(const Duration(minutes: 15)));
TicketMessage message({String sender = actor, String body = 'Hello'}) =>
    TicketMessage(id: messageId, senderId: sender, body: body, createdAt: now);
Ticket ticket({String status = 'open', int version = 1, String? assigned}) => Ticket(
    id: ticketId, subject: 'Support', category: 'general', status: status,
    messages: [message()], version: version, referenceNumber: 'T-1',
    createdAt: now, assignedStaffId: assigned);
http.Response receipt(Object value) => http.Response(jsonEncode(value), 200);
const input = TicketInput(subject: 'Support', category: 'general', message: 'Hello');

SupportTicketCommands commands(MockClient transport, StreamController<Session?> changes,
    {Session? initial, String Function()? key}) => SupportTicketCommands(
  baseUri: Uri.parse('https://api.test'), transport: transport,
  sessionChanges: changes.stream, initialSession: initial,
  newKey: key ?? () => 'test-idempotency-key-001');

void main() {
  test('ambiguous creation retries exact body and key without duplicate submission', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    final bodies = <String>[];
    final keys = <String?>[];
    var generated = 0;
    final attachments = [attachment];
    final c = commands(MockClient((r) async {
      expect(r.method, 'POST');
      expect(r.url.path, '/api/v1/tickets');
      expect(r.headers['authorization'], 'Bearer old-token');
      bodies.add(r.body);
      keys.add(r.headers['idempotency-key']);
      return bodies.length == 1 ? http.Response('unavailable', 503)
          : receipt(ticket().toJson());
    }), changes, initial: session('rider'),
        key: () => 'test-idempotency-key-${++generated}');
    addTearDown(changes.close);
    addTearDown(c.dispose);
    expect(await c.create(TicketInput(subject: 'Support', category: 'general',
      message: 'Hello', attachmentIds: attachments)), isFalse);
    expect(c.canRetry, isTrue);
    attachments.clear();
    expect(await c.create(input), isFalse);
    expect(await c.retry(), isTrue);
    expect(bodies.length, 2);
    expect(bodies.first, bodies.last);
    expect(keys.first, keys.last);
    expect(generated, 1);
    expect(c.created!.id, ticketId);
    expect(c.hasUnresolvedWrite, isFalse);
  });

  test('an unresolved write knows what it is, so another write never resends it', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    final c = commands(MockClient((r) async => http.Response('unavailable', 503)), changes, initial: session('rider'));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    expect(await c.reply(ticketId, const MessageInput(body: 'For this ticket')), isFalse);
    expect(c.pendingIs('reply', ticketId), isTrue);
    expect(c.pendingIs('reply', 'another-ticket'), isFalse);
    expect(c.pendingIs('create'), isFalse);
  });

  test('a write asks for the token of the account it began with', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    final owners = <Session>[];
    final started = session('rider');
    final c = SupportTicketCommands(baseUri: Uri.parse('https://api.test'), sessionChanges: changes.stream,
      initialSession: started, newKey: () => 'test-idempotency-key-001',
      accessToken: (owner) async { owners.add(owner); return 'renewed-token'; },
      transport: MockClient((r) async {
        expect(r.headers['authorization'], 'Bearer renewed-token');
        return receipt(ticket().toJson());
      }));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    expect(await c.create(input), isTrue);
    expect(owners.single, same(started));
  });

  test('control can reply only with exact permission and cannot create', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    var calls = 0;
    final c = commands(MockClient((r) async {
      calls++;
      expect(r.url.path, '/api/v1/tickets/$ticketId/messages');
      expect(jsonDecode(r.body), {'body': 'Hello'});
      return receipt(message().toJson());
    }), changes, initial: session('control'));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    expect(await c.create(input), isFalse);
    expect(await c.reply(ticketId, const MessageInput(body: 'Hello')), isFalse);
    changes.add(session('control', permissions: ['eng-02.addTicketMessage']));
    expect(await c.create(input), isFalse);
    expect(await c.reply(ticketId, const MessageInput(body: 'Hello')), isTrue);
    expect(c.sent!.id, messageId);
    expect(calls, 1);
  });

  test('session change rejects late receipt and never retries with new token', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    final response = Completer<http.Response>();
    var calls = 0;
    final c = commands(MockClient((r) {
      calls++;
      expect(r.headers['authorization'], 'Bearer old-token');
      return response.future;
    }), changes, initial: session('rider'));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    final pending = c.create(input);
    await Future<void>.delayed(Duration.zero);
    changes.add(session('rider', token: 'new-token'));
    response.complete(receipt(ticket().toJson()));
    expect(await pending, isFalse);
    expect(c.created, isNull);
    expect(await c.retry(), isFalse);
    expect(calls, 1);
  });

  test('synchronous logout blocks dispatch and revoked authorization clears pending', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    var calls = 0;
    final c = commands(MockClient((_) async {
      calls++;
      return http.Response('unauthorized', 401);
    }), changes, initial: session('captain'));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    void logout() { if (c.busy) c.bindSession(null); }
    c.addListener(logout);
    expect(await c.create(input), isFalse);
    expect(calls, 0);
    c.removeListener(logout);
    changes.add(session('captain'));
    expect(await c.create(input), isFalse);
    expect(calls, 1);
    expect(c.canCreate, isFalse);
    expect(c.canRetry, isFalse);
  });

  test('wrong sender receipt is never presented as successful', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    final c = commands(MockClient((_) async =>
      receipt(message(sender: ticketId).toJson())), changes, initial: session('rider'));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    expect(await c.reply(ticketId, const MessageInput(body: 'Hello')), isFalse);
    expect(c.sent, isNull);
    expect(c.hasUnresolvedWrite, isTrue);
    expect(c.error, isNotNull);
  });

  test('control update uses exact version without inventing idempotency header', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    var calls = 0;
    final c = commands(MockClient((r) async {
      calls++;
      expect(r.method, 'PUT');
      expect(r.url.path, '/api/v1/tickets/$ticketId');
      expect(r.headers['if-match'], '"1"');
      expect(r.headers['idempotency-key'], isNull);
      expect(jsonDecode(r.body), {'status': 'inProgress', 'assignedStaffId': actor});
      return receipt(ticket(status: 'inProgress', version: 2, assigned: actor).toJson());
    }), changes, initial: session('control', permissions: ['eng-02.updateTicket']));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    expect(await c.update(ticket(), const TicketUpdate(status: 'closed', message: 'Done')), isFalse);
    expect(await c.update(ticket(), const TicketUpdate(status: 'open', message: 'Hello')), isFalse);
    expect(await c.update(ticket(), const TicketUpdate(status: 'inProgress', assignedStaffId: actor)), isTrue);
    expect(c.changed!.version, 2);
    expect(c.created, isNull);
    expect(calls, 1);
  });

  test('ambiguous update or stale version requires reconciliation, not retry', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    var calls = 0;
    final c = commands(MockClient((r) async {
      calls++;
      expect(r.headers['if-match'], calls == 1 ? '"1"' : '"2"');
      return http.Response('conflict', calls == 1 ? 503 : 412);
    }), changes, initial: session('control', permissions: ['eng-02.updateTicket']));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    const update = TicketUpdate(status: 'inProgress', assignedStaffId: actor);
    expect(await c.update(ticket(), update), isFalse);
    expect(c.requiresReconciliation, isTrue);
    expect(c.hasUnresolvedWrite, isTrue);
    expect(await c.retry(), isFalse);
    expect(await c.update(ticket(version: 2), update), isFalse);
    expect(calls, 1);
    // Runtime must reconcile against an authoritative read before reset.
    c.reset();
    expect(await c.update(ticket(version: 2), update), isFalse);
    expect(c.requiresReconciliation, isTrue);
    expect(calls, 2);
  });

  test('close reuses exact key and If-Match and returns a distinct change receipt', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    final keys = <String?>[];
    final c = commands(MockClient((r) async {
      expect(r.method, 'POST');
      expect(r.url.path, '/api/v1/tickets/$ticketId/close');
      expect(r.headers['if-match'], '"1"');
      expect(jsonDecode(r.body), {'reasonCode': 'resolved'});
      keys.add(r.headers['idempotency-key']);
      return keys.length == 1 ? http.Response('offline', 503)
          : receipt(ticket(status: 'closed', version: 2).toJson());
    }), changes, initial: session('control', permissions: ['eng-02.closeTicket']));
    addTearDown(changes.close);
    addTearDown(c.dispose);
    expect(await c.close(ticket(), const Reason(reasonCode: 'resolved')), isFalse);
    expect(c.canRetry, isTrue);
    expect(await c.retry(), isTrue);
    expect(keys.length, 2);
    expect(keys.first, isNotNull);
    expect(keys.first, keys.last);
    expect(c.changed!.status, 'closed');
    expect(c.created, isNull);
    expect(c.hasUnresolvedWrite, isFalse);
  });
}
