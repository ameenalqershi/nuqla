import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'session_repository_test.dart' show MemoryVault, session;

void main() {
  test('OTP challenge and session controller use API results', () async {
    var sends = 0;
    final dependencies = AppDependencies(
      role: 'rider',
      baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault(),
      transport: MockClient((request) async {
        if (request.url.path == '/api/v1/auth/otp') {
          sends++;
          expect(jsonDecode(request.body)['phone'], '+967777123456');
          return http.Response(
            jsonEncode({
              'challengeId': '22222222-2222-4222-8222-222222222222',
              'expiresAt': DateTime.now()
                  .toUtc()
                  .add(const Duration(minutes: 5))
                  .toIso8601String(),
              'resendAfter': DateTime.now()
                  .toUtc()
                  .add(const Duration(seconds: 60))
                  .toIso8601String(),
            }),
            200,
          );
        }
        expect(request.url.path, '/api/v1/auth/otp/verify');
        expect(jsonDecode(request.body)['code'], '123456');
        return http.Response(
          jsonEncode(
            session(
              DateTime.now().toUtc().add(const Duration(minutes: 15)),
              'verified',
            ).toJson(),
          ),
          200,
        );
      }),
    );
    addTearDown(dependencies.dispose);
    await dependencies.auth.restore();
    expect(sends, 0);
    await dependencies.auth.request('+967777123456');
    expect(sends, 1);
    expect(dependencies.auth.challenge, isNotNull);
    await dependencies.auth.verify('123456');
    expect(dependencies.auth.session, isNotNull);
    expect(dependencies.auth.error, isNull);
  });
}
