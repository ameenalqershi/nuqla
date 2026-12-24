import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/authentication/data/api_session_repository.dart';
import 'package:nuqla_app/src/authentication/data/session_guard_client.dart';
import 'package:nuqla_app/src/authentication/domain/session_vault.dart';

final start = DateTime.utc(2026, 12, 24, 9);
const captain = '11111111-1111-4111-8111-111111111111';

Session session(String token) => Session(accessToken: token, refreshToken: 'refresh-$token',
    expiresAt: start.add(const Duration(minutes: 15)), actorId: captain, role: 'captain', permissions: const []);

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

http.Response _refused() => http.Response.bytes(utf8.encode(jsonEncode({'type': 'about:blank', 'title': 'سجّل الدخول للمتابعة', 'status': 401,
  'code': 'authentication_required', 'traceId': 't'})), 401, headers: {'content-type': 'application/problem+json'});

/// A repository whose requests go through the guard, as in the app.
(ApiSessionRepository, _Vault, List<Session?>) _wire(Future<http.Response> Function(http.Request) server) {
  final vault = _Vault(session('first'));
  late final ApiSessionRepository repository;
  final transport = SessionGuardClient(MockClient(server), (token) => repository.refused(token));
  repository = ApiSessionRepository(baseUri: Uri.parse('https://api.test'), role: 'captain', vault: vault,
      now: () => start, transport: transport);
  final announced = <Session?>[];
  repository.changes.listen(announced.add);
  return (repository, vault, announced);
}

Future<void> _settle() async { for (var i = 0; i < 5; i++) { await Future<void>.delayed(Duration.zero); } }

void main() {
  // The staff suspended the captain, or the captain signed out on another phone: the server
  // ends the session at once, while the token here has not yet run out.
  test('a session the server ended signs the person out here', () async {
    final asked = <String>[];
    final (repository, vault, announced) = _wire((r) async {
      asked.add(r.url.path);
      return _refused();
    });
    addTearDown(repository.dispose);
    expect((await repository.restore())?.accessToken, 'first');
    await expectLater(repository.api.getCaptain(), throwsA(isA<ApiException>()));
    await _settle();
    expect(asked, ['/api/v1/captains/me', '/api/v1/auth/refresh']);
    expect(announced, [null]);
    expect(vault.value, isNull);
    expect(await repository.accessToken(), isNull);
  });

  test('a token refused after a renewal elsewhere is renewed once, and the person stays signed in', () async {
    var renewals = 0;
    final (repository, vault, announced) = _wire((r) async {
      if (r.url.path == '/api/v1/auth/refresh') { renewals++; return http.Response(jsonEncode(session('second').toJson()), 200); }
      return r.headers['Authorization'] == 'Bearer second' ? http.Response('{}', 200) : _refused();
    });
    addTearDown(repository.dispose);
    await repository.restore();
    await expectLater(repository.api.getCaptain(), throwsA(isA<ApiException>()));
    await expectLater(repository.api.getCaptain(), throwsA(isA<ApiException>()));
    await _settle();
    expect(renewals, 1);
    expect(announced, isEmpty);
    expect(vault.value?.accessToken, 'second');
    expect(await repository.accessToken(), 'second');
  });

  test('a refusal that could not be checked keeps the person signed in', () async {
    final (repository, vault, announced) = _wire((r) async {
      if (r.url.path == '/api/v1/auth/refresh') throw http.ClientException('offline');
      return _refused();
    });
    addTearDown(repository.dispose);
    await repository.restore();
    await expectLater(repository.api.getCaptain(), throwsA(isA<ApiException>()));
    await _settle();
    expect(announced, isEmpty);
    expect(vault.value?.accessToken, 'first');
  });

  test('a refusal of a request without a token, such as a wrong code, asks nothing more', () async {
    final asked = <String>[];
    final (repository, _, announced) = _wire((r) async { asked.add(r.url.path); return _refused(); });
    addTearDown(repository.dispose);
    await expectLater(repository.verifyOtp('22222222-2222-4222-8222-222222222222', '000000'), throwsA(isA<ApiException>()));
    await _settle();
    expect(asked, ['/api/v1/auth/otp/verify']);
    expect(announced, isEmpty);
  });
}
