import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/authentication/application/auth_controller.dart';
import 'package:nuqla_app/src/authentication/data/api_session_repository.dart';
import 'package:nuqla_app/src/authentication/domain/session_vault.dart';
import 'package:nuqla_app/src/network/timeout_client.dart';

final start = DateTime.utc(2026, 12, 18, 9);
const captain = '11111111-1111-4111-8111-111111111111';

Session session(String token, DateTime at, {List<String> permissions = const []}) => Session(
  accessToken: token, refreshToken: 'refresh-$token', expiresAt: at.add(const Duration(minutes: 15)),
  actorId: captain, role: 'captain', permissions: permissions);

final class _Vault implements SessionVault {
  _Vault(this.value);
  Session? value;
  @override
  Future<Session?> read() async => value;
  @override
  Future<void> write(Session session) async => value = session;
  @override
  Future<void> clear() async => value = null;
}

void main() {
  // The server gives a token for 15 minutes. A captain online for hours must keep working
  // without the screens taking each renewal for another person signing in.
  test('a renewed token is used for the next request and is not announced as a new account', () async {
    var clock = start;
    final vault = _Vault(session('first', start));
    var renewals = 0;
    late final ApiSessionRepository repository;
    repository = ApiSessionRepository(baseUri: Uri.parse('https://api.test'), role: 'captain', vault: vault,
      now: () => clock, transport: MockClient((r) async {
        expect(r.url.path, '/api/v1/auth/refresh');
        renewals++;
        return http.Response(jsonEncode(session('second', clock).toJson()), 200);
      }));
    addTearDown(repository.dispose);
    final announced = <Session?>[];
    repository.changes.listen(announced.add);

    expect((await repository.restore())?.accessToken, 'first');
    expect(await repository.accessToken(), 'first');
    clock = start.add(const Duration(minutes: 16));
    expect(await repository.accessToken(), 'second');
    expect(await repository.accessToken(), 'second');
    await Future<void>.delayed(Duration.zero);
    expect(renewals, 1);
    expect(announced, isEmpty);
    expect(vault.value?.accessToken, 'second');
  });

  test('a renewal that brings other permissions is announced', () async {
    var clock = start;
    late final ApiSessionRepository repository;
    repository = ApiSessionRepository(baseUri: Uri.parse('https://api.test'), role: 'captain',
      vault: _Vault(session('first', start)), now: () => clock,
      transport: MockClient((r) async =>
          http.Response(jsonEncode(session('second', clock, permissions: ['extra']).toJson()), 200)));
    addTearDown(repository.dispose);
    final announced = <Session?>[];
    repository.changes.listen(announced.add);
    await repository.restore();
    clock = start.add(const Duration(minutes: 16));
    await repository.accessToken();
    await Future<void>.delayed(Duration.zero);
    expect(announced.single?.permissions, ['extra']);
  });

  test('new rights are fetched while the token still runs, and signing out alone is not an ending by the server', () async {
    late final ApiSessionRepository repository;
    final asked = <String>[];
    repository = ApiSessionRepository(baseUri: Uri.parse('https://api.test'), role: 'captain',
      vault: _Vault(session('first', start)), now: () => start,
      transport: MockClient((r) async {
        asked.add(r.url.path);
        return r.url.path.endsWith('/logout')
            ? http.Response('', 204)
            : http.Response(jsonEncode(session('second', start, permissions: ['extra']).toJson()), 200);
      }));
    addTearDown(repository.dispose);
    final auth = AuthController(repository);
    addTearDown(auth.dispose);
    await repository.renew();
    expect(asked, isEmpty, reason: 'nobody is signed in yet');
    await auth.restore();
    await repository.renew();
    await Future<void>.delayed(Duration.zero);
    expect(auth.session?.permissions, ['extra']);
    expect(auth.endedByServer, isFalse);
    await auth.logout();
    await Future<void>.delayed(Duration.zero);
    expect(auth.session, isNull);
    expect(auth.endedByServer, isFalse);
  });

  test('the sign-in screen knows that the server ended the session', () async {
    final repository = ApiSessionRepository(baseUri: Uri.parse('https://api.test'), role: 'captain',
      vault: _Vault(session('first', start)), now: () => start,
      transport: MockClient((r) async => http.Response(
        jsonEncode({'type': 'about:blank', 'title': 'x', 'status': 401, 'code': 'invalid_or_expired_token', 'traceId': 't'}), 401,
        headers: {'content-type': 'application/problem+json'})));
    addTearDown(repository.dispose);
    final auth = AuthController(repository);
    addTearDown(auth.dispose);
    await auth.restore();
    await repository.refused('first');
    await Future<void>.delayed(Duration.zero);
    expect(auth.session, isNull);
    expect(auth.endedByServer, isTrue);
  });

  test('opening the app without a network keeps the stored session instead of asking to sign in again', () async {
    final vault = _Vault(session('first', start));
    final repository = ApiSessionRepository(baseUri: Uri.parse('https://api.test'), role: 'captain', vault: vault,
      now: () => start.add(const Duration(hours: 8)),
      transport: MockClient((r) async => throw const SocketException('offline')));
    addTearDown(repository.dispose);
    expect((await repository.restore())?.actorId, captain);
    expect(vault.value, isNotNull);
  });

  test('a refused renewal still signs out', () async {
    final vault = _Vault(session('first', start));
    final repository = ApiSessionRepository(baseUri: Uri.parse('https://api.test'), role: 'captain', vault: vault,
      now: () => start.add(const Duration(days: 40)),
      transport: MockClient((r) async => http.Response('{}', 401)));
    addTearDown(repository.dispose);
    expect(await repository.restore(), isNull);
    expect(vault.value, isNull);
  });

  test('a large photo gets time to upload on a slow link; a plain request keeps 20 seconds', () {
    final plain = http.Request('GET', Uri.parse('https://api.test/x'));
    final photo = http.Request('PUT', Uri.parse('https://files.test/x'))..bodyBytes = List.filled(6 * 1024 * 1024, 0);
    expect(TimeoutClient.limitFor(plain), const Duration(seconds: 20));
    // 6 MB at 32 KB/s is 192 seconds of sending.
    expect(TimeoutClient.limitFor(photo), const Duration(seconds: 212));
    // The largest photo still fits inside the 15 minutes an upload link lasts.
    final largest = http.Request('PUT', Uri.parse('https://files.test/x'))..bodyBytes = List.filled(20 * 1024 * 1024, 0);
    expect(TimeoutClient.limitFor(largest), lessThan(const Duration(minutes: 15)));
  });

  // Found by the live tests: a staff member back after a week signs in again while the app is still
  // renewing the session that ended. The late refusal of the old one must not sign out the new one.
  test('the refusal of an old session arriving after a new sign-in leaves the new session', () async {
    final clock = start.add(const Duration(days: 7));
    final vault = _Vault(session('old', start));
    final refused = Completer<http.Response>();
    final repository = ApiSessionRepository(baseUri: Uri.parse('https://api.test'), role: 'captain', vault: vault,
      now: () => clock, transport: MockClient((r) async => switch (r.url.path) {
        '/api/v1/auth/refresh' => refused.future,
        '/api/v1/auth/otp/verify' => http.Response(jsonEncode(session('new', clock).toJson()), 200),
        _ => http.Response('', 404),
      }));
    addTearDown(repository.dispose);
    final announced = <String?>[];
    repository.changes.listen((s) => announced.add(s?.accessToken));

    final restoring = repository.restore();
    await Future<void>.delayed(Duration.zero);
    expect((await repository.verifyOtp('22222222-2222-4222-8222-222222222222', '123456')).accessToken, 'new');
    refused.complete(http.Response(jsonEncode({'status': 401, 'code': 'authentication_required'}), 401,
        headers: {'content-type': 'application/problem+json'}));
    await restoring;
    await Future<void>.delayed(Duration.zero);

    expect(await repository.accessToken(), 'new');
    expect(vault.value?.accessToken, 'new');
    expect(announced, isNot(contains(null)));
  });
}
