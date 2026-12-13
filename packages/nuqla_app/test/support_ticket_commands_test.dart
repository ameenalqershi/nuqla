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
Ticket ticket() => Ticket(id: ticketId, subject: 'Support', category: 'general',
    status: 'open', messages: [message()], version: 1, referenceNumber: 'T-1', createdAt: now);
http.Response receipt(Object value) => http.Response(jsonEncode(value), 200);
const input = TicketInput(subject: 'Support', category: 'general', message: 'Hello');

SupportTicketCommands commands(MockClient transport, StreamController<Session?> changes,
    {Session? initial, String Function()? key}) => SupportTicketCommands(
  baseUri: Uri.parse('https://api.test'), transport: transport,
  sessionChanges: changes.stream, initialSession: initial, now: () => now,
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
}
