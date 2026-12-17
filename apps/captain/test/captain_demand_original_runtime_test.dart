import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'settlements_original_runtime_test.dart' show MemoryVault, actor;

void main() {
  Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
  Future<void> until(WidgetTester tester, Finder finder) async {
    for (var i = 0; i < 60 && finder.evaluate().isEmpty; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
      await tester.pump(const Duration(milliseconds: 50));
    }
    expect(finder, findsOneWidget);
    await tester.pumpAndSettle();
  }
  final opened = <Uri>[];
  Future<void> open(WidgetTester tester, List<ZoneDemand> zones) async {
    opened.clear();
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'captain', enableZones: true, baseUri: Uri.parse('https://api.test'), openLink: (link) async { opened.add(link); return true; },
      vault: MemoryVault(Session(accessToken: 'live', refreshToken: 'refresh', expiresAt: DateTime.now().toUtc().add(const Duration(hours: 1)), actorId: actor, role: 'captain', permissions: const [])),
      transport: MockClient((r) async {
        expect(r.url.path, '/api/v1/demand-map');
        return http.Response(jsonEncode(ZoneDemandMap(zones: zones, generatedAt: DateTime.now().toUtc()).toJson()), 200, headers: {'content-type': 'application/json; charset=utf-8'});
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: 53, dependencies: deps));
    await until(tester, screen(53));
    await tester.tap(find.byKey(const ValueKey('captain-53-fig-32:2682')));
    await until(tester, screen(10));
  }
  ZoneDemand zone(int n, String demand, int pending) => ZoneDemand(zoneId: 'a000000$n-2222-4222-8222-222222222222', zoneName: 'منطقة $n', demand: demand,
      availableCaptains: 1, pendingTrips: pending, center: GeoPoint(latitude: 15.0 + n, longitude: 44.2));

  testWidgets('original 10 names the busiest zone and opens the way to it', (tester) async {
    await open(tester, [zone(1, 'low', 0), zone(2, 'balanced', 1), zone(3, 'high', 4)]);
    await until(tester, find.text('منطقة 3 • طلب مرتفع الآن'));
    expect(find.text('منطقة 3 • منطقة 2'), findsOneWidget);
    expect(find.textContaining('السبعين • '), findsNothing);
    await tester.tap(find.byKey(const ValueKey('captain-10-fig-32:2766')));
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 50))); await tester.pumpAndSettle();
    expect((opened.single.host, opened.single.queryParameters['destination']), ('www.google.com', '18.0,44.2'));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a quiet city is not presented as busy', (tester) async {
    await open(tester, [zone(1, 'low', 0)]);
    await until(tester, find.text('منطقة 1 • طلب منخفض الآن'));
    expect(find.text('لا توجد طلبات بانتظار كابتن الآن'), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });
}
