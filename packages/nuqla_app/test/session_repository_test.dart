import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/authentication/data/api_session_repository.dart';
import 'package:nuqla_app/src/authentication/domain/session_vault.dart';

class MemoryVault implements SessionVault {
  Session? value;
  @override Future<Session?> read() async => value;
  @override Future<void> write(Session session) async { value = session; }
  @override Future<void> clear() async { value = null; }
}
Session session(DateTime expires, String token) => Session(accessToken: token,
  refreshToken: 'refresh-$token', expiresAt: expires,
  actorId: '11111111-1111-4111-8111-111111111111', role: 'rider', permissions: []);
void main() {
  test('concurrent callers share one refresh and persist the rotated session', () async {
    final now = DateTime.utc(2026, 12, 13);
    final vault = MemoryVault()..value = session(now.add(const Duration(minutes: 5)), 'old');
    var clock = now;
    var refreshes = 0;
    final repo = ApiSessionRepository(baseUri: Uri.parse('https://api.test'), role: 'rider', vault: vault, now: () => clock,
      transport: MockClient((request) async {
        expect(request.url.path, '/api/v1/auth/refresh'); refreshes++;
        await Future<void>.delayed(const Duration(milliseconds: 10));
        return http.Response(jsonEncode(session(clock.add(const Duration(minutes: 15)), 'new').toJson()), 200);
      }));
    addTearDown(repo.dispose);
    await repo.restore(); clock = now.add(const Duration(minutes: 6));
    final tokens = await Future.wait(List.generate(5, (_) => repo.accessToken()));
    expect(tokens, everyElement('new')); expect(refreshes, 1); expect(vault.value!.accessToken, 'new');
  });
  test('logout clears device credentials even if network is unavailable', () async {
    final vault = MemoryVault()..value = session(DateTime.now().toUtc().add(const Duration(hours: 1)), 'old');
    final repo = ApiSessionRepository(baseUri: Uri.parse('https://api.test'), role: 'rider', vault: vault,
      transport: MockClient((_) async => throw http.ClientException('offline')));
    addTearDown(repo.dispose); await repo.restore();
    await expectLater(repo.logout(), throwsA(isA<http.ClientException>()));
    expect(vault.value, isNull); expect(await repo.accessToken(), isNull);
  });
}
