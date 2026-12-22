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
  testWidgets('opt-in original dashboard uses restored session and real returned values', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final vault = MemoryVault();
    final initial = session();
    vault.value = Session(accessToken: initial.accessToken, refreshToken: initial.refreshToken,
      expiresAt: initial.expiresAt, actorId: initial.actorId, role: initial.role,
      permissions: ['adm-01.getDashboard']);
    var dashboardCalls = 0;
    final deps = AppDependencies(role: 'control', baseUri: Uri.parse('https://api.test'),
      vault: vault, enableReportingDashboard: true, transport: MockClient((r) async {
        expect(r.method, 'GET');
        expect(r.url.path, '/api/v1/dashboard');
        expect(r.headers['authorization'], 'Bearer access-token-verified');
        dashboardCalls++;
        if (dashboardCalls > 1) return http.Response('', 503);
        return jsonResponse(OperationsDashboard(cityId: addressId, cityName: 'المدينة الفعلية',
          generatedAt: DateTime.now().toUtc(), todayTrips: 17, tripChangeBasisPoints: 250,
          todayRevenue: const Money(minorUnits: 12345, currency: 'YER'), revenueChangeBasisPoints: -125,
          availableCaptains: 8, pendingTrips: 6, openAlerts: 2, pendingCaptainReviews: 4,
          daily: []).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens,
      start: 38, home: 1, dependencies: deps));
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('screen-1')), findsOneWidget);
    expect(dashboardCalls, 1);
    // pumpAndSettle only waits for frames; it does not wait for the HTTP
    // response body/stream to finish. Await the rendered result with a
    // bounded real-async interval, then keep the original exact assertions.
    for (var attempt = 0; attempt < 50 && find.text('17').evaluate().isEmpty; attempt++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
      await tester.pump(const Duration(milliseconds: 20));
    }
    expect(find.text('17'), findsOneWidget);
    expect(find.text('123.45 ر.ي'), findsOneWidget);
    expect(find.text('↑ 2.5%'), findsOneWidget);
    expect(find.text('↓ 1.3%'), findsOneWidget);
    expect(tester.widget<Text>(find.text('↓ 1.3%')).style!.color, const Color(0xFFB8463E), reason: 'a fall is not good news');
    expect(find.text('تنبيهان يحتاجان إجراء'), findsOneWidget);
    expect(find.text('4 قيد المراجعة'), findsOneWidget);
    expect(find.text('1,284'), findsNothing);
    expect(find.text('الأداء — غير متاح'), findsOneWidget);
    await tapKey(tester, 'design-dashboard-refresh');
    expect(dashboardCalls, 2);
    expect(find.text('123.45 ر.ي'), findsNothing);
    expect(find.text('اضغط للتحديث'), findsOneWidget);
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original dashboard remains disabled without opt-in or permission', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    for (final enabled in [false, true]) {
      final vault = MemoryVault();
      final initial = session();
      vault.value = Session(accessToken: initial.accessToken, refreshToken: initial.refreshToken,
        expiresAt: initial.expiresAt, actorId: initial.actorId, role: initial.role,
        permissions: enabled ? [] : ['adm-01.getDashboard']);
      var calls = 0;
      final deps = AppDependencies(role: 'control', baseUri: Uri.parse('https://api.test'),
        vault: vault, enableReportingDashboard: enabled, transport: MockClient((r) async {
          calls++;
          throw StateError('Unexpected dashboard request');
        }));
      await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens,
        start: 38, home: 1, dependencies: deps));
      await tester.pumpAndSettle();
      expect(find.byKey(const ValueKey('screen-1')), findsOneWidget);
      expect(calls, 0);
      expect(find.byKey(const ValueKey('design-dashboard-refresh')), findsNothing);
      expect(find.text('1,284'), findsNothing);
      expect(tester.takeException(), isNull);
      await tester.pumpWidget(const SizedBox());
      deps.dispose();
    }
  });

  testWidgets('original C13/C30 pricing reads explicit live rule and never performs mutation', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    const scope = ControlPricingScope(
      zoneId: addressId, economyCategoryId: actor,
      taxiCategoryId: challenge, familyCategoryId: placeId);
    final initial = session();
    final vault = MemoryVault()..value = Session(
      accessToken: initial.accessToken, refreshToken: initial.refreshToken,
      expiresAt: initial.expiresAt, actorId: initial.actorId, role: initial.role,
      permissions: ['prc-01.listPricing']);
    final requests = <http.Request>[];
    final deps = AppDependencies(role: 'control', baseUri: Uri.parse('https://api.test'),
      vault: vault, controlPricingScope: scope, transport: MockClient((r) async {
        requests.add(r);
        expect(r.method, 'GET');
        expect(r.url.path, '/api/v1/pricing-rules');
        expect(r.headers['authorization'], 'Bearer access-token-verified');
        return jsonResponse(PricingRulePage(items: [PricingRule(
          id: '55555555-5555-4555-8555-555555555555',
          zoneId: addressId, categoryId: actor,
          baseFare: const Money(minorUnits: 12345, currency: 'YER'),
          perKm: const Money(minorUnits: 250, currency: 'YER'),
          perMinute: const Money(minorUnits: 100, currency: 'YER'),
          minimumFare: const Money(minorUnits: 15000, currency: 'YER'),
          commissionBasisPoints: 1000, enabled: true, version: 2,
          waitingPerMinute: const Money(minorUnits: 200, currency: 'YER'),
          peakMultiplierBasisPoints: 12000,
          effectiveFrom: DateTime.now().toUtc().subtract(const Duration(minutes: 1)),
        )]).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens,
      start: 38, home: 1, dependencies: deps));
    await tester.pumpAndSettle();
    await tapKey(tester, 'control-01-fig-19:2431');
    await tapKey(tester, 'control-26-fig-19:2374');
    for (var attempt = 0; attempt < 50 && find.text('سعر البداية 123.45 ر.ي').evaluate().isEmpty; attempt++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
      await tester.pump(const Duration(milliseconds: 20));
    }
    expect(find.byKey(const ValueKey('screen-13')), findsOneWidget);
    expect(find.text('سعر البداية 123.45 ر.ي'), findsOneWidget);
    expect(find.text('سعر البداية 400 ر.ي'), findsNothing);
    expect(find.text('سعر البداية 500 ر.ي'), findsNothing);
    expect(requests.length, 1);
    await tapKey(tester, 'control-13-fig-19:2272');
    expect(find.byKey(const ValueKey('screen-30')), findsOneWidget);
    expect(find.text('123.45 ر.ي'), findsOneWidget);
    expect(find.text('400'), findsNothing);
    expect(find.text('التعديل غير متاح'), findsOneWidget);
    await tapKey(tester, 'control-30-fig-32:2878');
    expect(find.byKey(const ValueKey('screen-30')), findsOneWidget);
    expect(requests.length, 1);
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original pricing does not show fixtures without deployment scope', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final initial = session();
    final vault = MemoryVault()..value = Session(
      accessToken: initial.accessToken, refreshToken: initial.refreshToken,
      expiresAt: initial.expiresAt, actorId: initial.actorId, role: initial.role,
      permissions: ['prc-01.listPricing']);
    final deps = AppDependencies(role: 'control', baseUri: Uri.parse('https://api.test'),
      vault: vault, transport: MockClient((_) async => throw StateError('unexpected transport')));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens,
      start: 38, home: 13, dependencies: deps));
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('screen-13')), findsOneWidget);
    expect(find.text('سعر البداية 400 ر.ي'), findsNothing);
    expect(find.text('سعر البداية 500 ر.ي'), findsNothing);
    expect(find.text('غير متاح'), findsWidgets);
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original C11/C59 catalog resolves explicit category identity and disables writes', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final initial = session();
    final vault = MemoryVault()..value = Session(
      accessToken: initial.accessToken, refreshToken: initial.refreshToken,
      expiresAt: initial.expiresAt, actorId: initial.actorId, role: initial.role,
      permissions: ['cap-02.listCategories']);
    final calls = <String>[];
    const scope = ControlPricingScope(zoneId: addressId, economyCategoryId: actor,
      taxiCategoryId: challenge, familyCategoryId: placeId);
    final deps = AppDependencies(role: 'control', baseUri: Uri.parse('https://api.test'),
      vault: vault, controlPricingScope: scope, transport: MockClient((r) async {
        calls.add('${r.method} ${r.url.path}');
        expect(r.method, 'GET');
        expect(r.url.path, '/api/v1/vehicle-categories');
        expect(r.headers['authorization'], 'Bearer access-token-verified');
        // Returned order is deliberately different from the Figma positions.
        return jsonResponse(const VehicleCategoryPage(items: [
          VehicleCategory(id: challenge, name: 'فئة ثانية فعلية', seats: 6, enabled: false, version: 2),
          VehicleCategory(id: actor, name: 'فئة أولى فعلية', seats: 3, enabled: true,
            version: 4, vehicleRequirements: 'وثائق معتمدة'),
        ]).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens,
      start: 38, home: 1, dependencies: deps));
    await tester.pumpAndSettle();
    await tapKey(tester, 'control-01-fig-19:2431');
    await tapKey(tester, 'control-26-fig-19:2368');
    await tapKey(tester, 'control-06-fig-19:2238');
    for (var attempt = 0; attempt < 50 && find.text('فئة أولى فعلية').evaluate().isEmpty; attempt++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
      await tester.pump(const Duration(milliseconds: 20));
    }
    expect(find.byKey(const ValueKey('screen-11')), findsOneWidget);
    expect(find.text('فئة أولى فعلية'), findsOneWidget);
    expect(find.text('142 مركبة'), findsNothing);
    expect(find.text('8 مركبات'), findsNothing);
    expect(find.byKey(const ValueKey('control-11-fig-32:2836')), findsNothing);
    await tapKey(tester, 'control-11-fig-32:2832');
    expect(find.byKey(const ValueKey('screen-59')), findsOneWidget);
    expect(find.text('فئة أولى فعلية'), findsOneWidget);
    expect(find.text('3'), findsOneWidget);
    expect(find.text('وثائق معتمدة'), findsOneWidget);
    expect(find.text('التعديل غير متاح'), findsOneWidget);
    await tapKey(tester, 'control-59-fig-32:2922');
    expect(find.byKey(const ValueKey('screen-59')), findsOneWidget);
    expect(calls, ['GET /api/v1/vehicle-categories']);
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

}
