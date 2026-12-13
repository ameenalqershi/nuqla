import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'package:nuqla_control/features/design/generated/screen_38.dart';

class MemoryVault implements SessionVault {
  Session? value;
  @override
  Future<Session?> read() async => value;
  @override
  Future<void> write(Session session) async {
    value = session;
  }

  @override
  Future<void> clear() async {
    value = null;
  }
}

const actor = '11111111-1111-4111-8111-111111111111';
const challenge = '22222222-2222-4222-8222-222222222222';
const addressId = '33333333-3333-4333-8333-333333333333';
const placeId = '44444444-4444-4444-8444-444444444444';
final address = Address(
  id: addressId,
  label: 'صنعاء',
  formattedAddress: 'شارع حدة، صنعاء',
  point: const GeoPoint(latitude: 15.33, longitude: 44.2),
);
Session session() => Session(
  accessToken: 'access-token-verified',
  refreshToken: 'refresh-token-verified',
  expiresAt: DateTime.now().toUtc().add(const Duration(minutes: 15)),
  actorId: actor,
  role: 'control',
  permissions: [],
);
http.Response jsonResponse(Object value) => http.Response(
  jsonEncode(value),
  200,
  headers: {'content-type': 'application/json'},
);
Future<void> tapKey(WidgetTester t, String id) async {
  await t.pumpAndSettle();
  final button = find.byKey(ValueKey(id));
  final c = t.element(button);
  ScaffoldMessenger.maybeOf(c)?.clearSnackBars();
  await t.pumpAndSettle();
  await t.runAsync(() async {
    await t.tap(button);
    await Future<void>.delayed(const Duration(milliseconds: 100));
  });
  await t.pumpAndSettle();
}

void main() {
  testWidgets(
    'original control screens drive real client authentication, not a substitute page',
    (tester) async {
      await tester.binding.setSurfaceSize(const Size(390, 844));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      final requests = <http.Request>[];
      final vault = MemoryVault();
      final deps = AppDependencies(
        role: 'control',
        baseUri: Uri.parse('https://api.test'),
        vault: vault,
        transport: MockClient((r) async {
          requests.add(r);
          switch (r.url.path) {
            case '/api/v1/auth/otp':
              expect(jsonDecode(r.body)['phone'], '+967777123456');
              return jsonResponse({
                'challengeId': challenge,
                'expiresAt': DateTime.now()
                    .toUtc()
                    .add(const Duration(minutes: 5))
                    .toIso8601String(),
                'resendAfter': DateTime.now()
                    .toUtc()
                    .add(const Duration(seconds: 60))
                    .toIso8601String(),
              });
            case '/api/v1/auth/otp/verify':
              expect(jsonDecode(r.body)['code'], '123456');
              expect(jsonDecode(r.body)['challengeId'], challenge);
              return jsonResponse(session().toJson());
            case '/api/v1/auth/admin':
              expect(jsonDecode(r.body), {
                'email': 'admin@example.com',
                'password': 'strong-password',
                'otpCode': '123456',
              });
              return jsonResponse(session().toJson());
            case '/api/v1/me/places':
              return jsonResponse({'items': []});
            default:
              throw StateError(r.url.path);
          }
        }),
      );
      addTearDown(deps.dispose);
      await tester.pumpWidget(
        NuqlaRuntimeApp(
          role: 'control',
          screens: nuqlaScreens,
          start: 38,
          home: 1,
          dependencies: deps,
        ),
      );
      await tester.pumpAndSettle();
      expect(find.byType(ControlScreen38), findsOneWidget);
      await tester.enterText(
        find.byKey(const ValueKey('design-field-admin-email')),
        'admin@example.com',
      );
      await tester.enterText(
        find.byKey(const ValueKey('design-field-admin-secret')),
        'strong-password',
      );
      await tapKey(tester, 'control-38-fig-19:2412');
      expect(requests, isEmpty);
      expect(find.text('رمز تطبيق المصادقة'), findsOneWidget);
      await tester.enterText(
        find.byKey(const ValueKey('design-field-admin-secret')),
        '123456',
      );
      await tapKey(tester, 'control-38-fig-19:2412');
      expect(
        deps.auth.error,
        isNull,
        reason: 'requests: ${requests.map((r) => r.url.path).toList()}',
      );
      expect(deps.auth.session, isNotNull);
      expect(find.byKey(const ValueKey('screen-1')), findsOneWidget);
      expect(vault.value?.actorId, actor);
      expect(tester.takeException(), isNull);
      await tester.pumpWidget(const SizedBox());
    },
  );
}
