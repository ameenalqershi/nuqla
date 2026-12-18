import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/notifications/application/notice_inbox_controller.dart';
import 'package:nuqla_app/src/authentication/data/api_session_repository.dart';
import 'package:nuqla_app/src/authentication/domain/session_vault.dart';

const first = '11111111-1111-4111-8111-111111111111';
const second = '22222222-2222-4222-8222-222222222222';
final now = DateTime.utc(2026, 12, 13);
Notice notice(String id, {DateTime? readAt}) => Notice(
  id: id, title: 'Notice', body: 'Private', kind: 'support',
  createdAt: now, readAt: readAt,
);
http.Response page(List<Notice> items, {String? cursor}) => http.Response(
  jsonEncode(NoticePage(items: items, nextCursor: cursor).toJson()), 200,
);
Session session(String role, {List<String> permissions = const [], String actor = first}) =>
  Session(accessToken: 'test-access-token', refreshToken: 'test-refresh-token',
    expiresAt: now.add(const Duration(minutes: 15)), actorId: actor,
    role: role, permissions: permissions);

NoticeInboxController controller(MockClient transport, {
  StreamController<Session?>? changes, Session? initialSession,
  bool authenticated = true,
}) {
  final source = changes ?? StreamController<Session?>.broadcast();
  if (changes == null) addTearDown(source.close);
  return NoticeInboxController(
    NuqlaClient(baseUri: Uri.parse('https://api.test'),
      accessToken: () async => 'test-access-token', transport: transport),
    sessionChanges: source.stream,
    initialSession: authenticated ? initialSession ?? session('rider') : null,
  );
}

final class _InboxSessionVault implements SessionVault {
  _InboxSessionVault(this.value);
  Session? value;
  @override
  Future<Session?> read() async => value;
  @override
  Future<void> write(Session session) async { value = session; }
  @override
  Future<void> clear() async { value = null; }
}

void main() {
  test('generated transport loads pages and refreshes actual read timestamp', () async {
    final readAt = now.add(const Duration(minutes: 1));
    var calls = 0;
    final c = controller(MockClient((r) async {
      calls++;
      expect(r.headers['authorization'], 'Bearer test-access-token');
      if (calls == 3) {
        expect(r.method, 'POST');
        expect(r.url.path, '/api/v1/notifications/$first/read');
        return http.Response('', 204);
      }
      expect(r.method, 'GET');
      expect(r.url.path, '/api/v1/notifications');
      expect(r.url.queryParameters['limit'], '25');
      if (calls == 2) {
        expect(r.url.queryParameters['cursor'], 'next');
        return page([notice(second)]);
      }
      expect(r.url.queryParameters['cursor'], isNull);
      return calls == 1 ? page([notice(first)], cursor: 'next')
        : page([notice(first, readAt: readAt)]);
    }));
    addTearDown(c.dispose);
    await c.load();
    expect(c.hasMore, isTrue);
    await c.load(more: true);
    expect(c.items.map((n) => n.id), [first, second]);
    expect(c.hasMore, isFalse);
    expect(await c.markRead('unknown'), isFalse);
    expect(await c.markRead(first), isTrue);
    expect(c.items.single.readAt, readAt);
    expect(calls, 4);
  });

  test('reset and newer load discard old session responses', () async {
    final pending = <Completer<http.Response>>[];
    final c = controller(MockClient((_) {
      final result = Completer<http.Response>();
      pending.add(result);
      return result.future;
    }));
    addTearDown(c.dispose);
    final old = c.load();
    await Future<void>.delayed(Duration.zero);
    c.reset();
    final fresh = c.load();
    await Future<void>.delayed(Duration.zero);
    pending[1].complete(page([notice(second)]));
    await fresh;
    pending[0].complete(page([notice(first)]));
    await old;
    expect(c.items.single.id, second);
    expect(c.busy, isFalse);
  });

  test('logout during read never fetches or displays an old session page', () async {
    final write = Completer<http.Response>();
    var calls = 0;
    final c = controller(MockClient((r) {
      calls++;
      return r.method == 'POST' ? write.future
        : Future.value(page([notice(first)]));
    }));
    addTearDown(c.dispose);
    await c.load();
    final pending = c.markRead(first);
    await Future<void>.delayed(Duration.zero);
    c.reset();
    write.complete(http.Response('', 204));
    expect(await pending, isFalse);
    expect(c.items, isEmpty);
    expect(c.loaded, isFalse);
    expect(calls, 2);
  });

  test('duplicate IDs and cyclic pagination clear stale private state', () async {
    var calls = 0;
    final c = controller(MockClient((_) async {
      calls++;
      return calls == 1 ? page([notice(first)], cursor: 'next')
        : page([notice(first)], cursor: 'next');
    }));
    addTearDown(c.dispose);
    await c.load();
    await c.load(more: true);
    expect(c.error, isNotNull);
    expect(c.items, isEmpty);
    expect(c.hasMore, isFalse);
    expect(c.loaded, isFalse);
  });

  test('failed refresh after read clears private data and allows reload', () async {
    var calls = 0;
    final c = controller(MockClient((r) async {
      calls++;
      if (r.method == 'POST') return http.Response('', 204);
      if (calls == 3) return http.Response('unavailable', 503);
      return page([notice(first)]);
    }));
    addTearDown(c.dispose);
    await c.load();
    expect(await c.markRead(first), isFalse);
    expect(c.error, isNotNull);
    expect(c.items, isEmpty);
    await c.load();
    expect(c.items.single.id, first);
    expect(c.error, isNull);
  });

  test('authoritative stream independently gates control read and list', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    var calls = 0;
    final c = controller(MockClient((_) async {
      calls++;
      return page([notice(first)]);
    }), changes: changes, authenticated: false);
    addTearDown(changes.close);
    addTearDown(c.dispose);
    await c.load();
    expect(calls, 0);
    changes.add(session('control', permissions: ['eng-02.listNotifications']));
    expect(c.canList, isTrue);
    expect(c.canRead, isFalse);
    await c.load();
    expect(c.items.single.id, first);
    expect(await c.markRead(first), isFalse);
    expect(calls, 1);
    changes.add(session('control', permissions: ['eng-02.readNotification']));
    expect(c.canList, isFalse);
    expect(c.canRead, isTrue);
    expect(c.items, isEmpty);
    await c.load();
    expect(calls, 1);
    changes.add(null);
    expect(c.canRead, isFalse);
  });

  test('account change stream invalidates in-flight private page', () async {
    final changes = StreamController<Session?>.broadcast(sync: true);
    final pending = Completer<http.Response>();
    final c = controller(MockClient((_) => pending.future), changes: changes);
    addTearDown(changes.close);
    addTearDown(c.dispose);
    final old = c.load();
    await Future<void>.delayed(Duration.zero);
    changes.add(session('captain', actor: second));
    pending.complete(page([notice(first)]));
    await old;
    expect(c.items, isEmpty);
    expect(c.loaded, isFalse);
    expect(c.busy, isFalse);
    changes.addError(StateError('Session stream unavailable'));
    expect(c.canList, isFalse);
    expect(c.canRead, isFalse);
  });

  test('synchronous logout listener prevents a request before dispatch', () async {
    var calls = 0;
    final c = controller(MockClient((_) async {
      calls++;
      return page([notice(first)]);
    }));
    addTearDown(c.dispose);
    c.addListener(() {
      if (c.busy) c.bindSession(null);
    });
    await c.load();
    expect(calls, 0);
    expect(c.items, isEmpty);
    expect(c.canList, isFalse);
  });

  test('real session repository restore and token rotation keep the inbox of the same rider', () async {
    final vault = _InboxSessionVault(session('rider'));
    var clock = now;
    var listCalls = 0;
    var refreshCalls = 0;
    final repo = ApiSessionRepository(
      baseUri: Uri.parse('https://api.test'), role: 'rider', vault: vault,
      now: () => clock, transport: MockClient((request) async {
        if (request.url.path == '/api/v1/auth/refresh') {
          refreshCalls++;
          return http.Response(jsonEncode(Session(
            accessToken: 'rotated-access-token', refreshToken: 'rotated-refresh-token',
            expiresAt: clock.add(const Duration(minutes: 15)),
            actorId: first, role: 'rider', permissions: const [],
          ).toJson()), 200);
        }
        expect(request.url.path, '/api/v1/notifications');
        listCalls++;
        expect(request.headers['authorization'],
          listCalls == 1 ? 'Bearer test-access-token' : 'Bearer rotated-access-token');
        return page([notice(listCalls == 1 ? first : second)]);
      }),
    );
    addTearDown(repo.dispose);
    // A valid vault restore need not emit an event: pass its actual result.
    final restored = await repo.restore();
    expect(restored, isNotNull);
    final c = NoticeInboxController(repo.api,
      initialSession: restored, sessionChanges: repo.changes);
    addTearDown(c.dispose);
    await c.load();
    expect(c.items.single.id, first);
    clock = now.add(const Duration(minutes: 16));
    expect(await repo.accessToken(), 'rotated-access-token');
    await Future<void>.delayed(Duration.zero);
    expect(refreshCalls, 1);
    // Still the same rider: nothing is thrown away, and the next read uses the new token.
    expect(c.items.single.id, first);
    expect(c.canList, isTrue);
    await c.load();
    expect(c.items.single.id, second);
    expect(listCalls, 2);
  });

  test('real logout invalidates UI before network completes and clears persisted session', () async {
    final vault = _InboxSessionVault(session('rider'));
    final logoutStarted = Completer<void>();
    final logoutReply = Completer<http.Response>();
    var listCalls = 0;
    final repo = ApiSessionRepository(
      baseUri: Uri.parse('https://api.test'), role: 'rider', vault: vault,
      now: () => now, transport: MockClient((request) {
        if (request.url.path == '/api/v1/auth/logout') {
          expect(request.method, 'POST');
          logoutStarted.complete();
          return logoutReply.future;
        }
        expect(request.url.path, '/api/v1/notifications');
        listCalls++;
        return Future.value(page([notice(first)]));
      }),
    );
    addTearDown(repo.dispose);
    final restored = await repo.restore();
    final c = NoticeInboxController(repo.api,
      initialSession: restored, sessionChanges: repo.changes);
    addTearDown(c.dispose);
    await c.load();
    expect(c.items.single.id, first);
    // Required shared-runtime ordering, not an implicit repository guarantee.
    c.suspendSession();
    final pending = repo.logout();
    await logoutStarted.future;
    expect(c.items, isEmpty);
    expect(c.canList, isFalse);
    await c.load();
    expect(await c.markRead(first), isFalse);
    expect(listCalls, 1);
    logoutReply.complete(http.Response('', 204));
    await pending;
    await Future<void>.delayed(Duration.zero);
    expect(vault.value, isNull);
    expect(await repo.accessToken(), isNull);
    expect(c.canRead, isFalse);
  });

  test('transition fence drops queued sessions before and during logout', () async {
    final changes = StreamController<Session?>.broadcast();
    var calls = 0;
    final c = controller(MockClient((_) async {
      calls++;
      return page([notice(first)]);
    }), changes: changes);
    addTearDown(changes.close);
    addTearDown(c.dispose);
    await c.load();
    expect(c.items.single.id, first);
    // The asynchronous stream has an old session event queued for delivery.
    changes.add(session('rider'));
    c.suspendSession();
    changes.add(session('rider'));
    c.bindSession(session('rider')); // A direct late update is also ignored.
    await Future<void>.delayed(Duration.zero);
    expect(c.canList, isFalse);
    expect(c.canRead, isFalse);
    expect(c.items, isEmpty);
    await c.load();
    expect(calls, 1);
    changes.add(session('rider'));
    // Only the actual new authentication result can reopen the controller.
    c.resumeSession(session('control', actor: second,
      permissions: ['eng-02.listNotifications']));
    await Future<void>.delayed(Duration.zero);
    expect(c.canList, isTrue);
    expect(c.canRead, isFalse);
    expect(c.items, isEmpty);
    await c.load();
    expect(calls, 2);
    changes.add(null);
    await Future<void>.delayed(Duration.zero);
    expect(c.items, isEmpty);
    expect(c.canList, isFalse);
  });
}
