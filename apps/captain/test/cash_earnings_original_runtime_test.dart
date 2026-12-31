import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';

const _actor = '11111111-1111-4111-8111-111111111111';
class _Vault implements SessionVault {
  _Vault(this.value);
  Session? value;
  @override Future<Session?> read() async => value;
  @override Future<void> write(Session s) async { value = s; }
  @override Future<void> clear() async { value = null; }
}

Future<void> _until(WidgetTester tester, bool Function() ready) async {
  for (var i = 0; i < 60; i++) {
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
    await tester.pump(const Duration(milliseconds: 20));
    if (ready()) return;
  }
  fail('Original cash earnings state not reached');
}

void main() {
  testWidgets('original C08 binds actual period, net, hours and measured chart; clears on logout',
      (tester) async {
    // In the year of the period: a date of another year is written with its year.
    appClock = Clock.fixed(DateTime.utc(2026, 12, 17));
    addTearDown(() => appClock = const Clock());
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final session = Session(accessToken: 'earnings-live-token', refreshToken: 'refresh',
      expiresAt: DateTime.now().toUtc().add(const Duration(hours: 1)),
      actorId: _actor, role: 'captain', permissions: const []);
    final calls = <String>[];
    final earnings = Earnings(
      gross: const Money(minorUnits: 15000, currency: 'YER'),
      commission: const Money(minorUnits: 3000, currency: 'YER'),
      net: const Money(minorUnits: 12000, currency: 'YER'),
      trips: 3, onlineMinutes: 190,
      daily: const [
        DailyEarnings(day: '2026-12-15', amount: Money(minorUnits: 4000, currency: 'YER'),
            trips: 1, onlineMinutes: 125),
        DailyEarnings(day: '2026-12-16', amount: Money(minorUnits: 8000, currency: 'YER'),
            trips: 2, onlineMinutes: 65),
      ],
      from: DateTime.utc(2026, 12, 14, 21),
      to: DateTime.utc(2026, 12, 16, 21),
    );
    final deps = AppDependencies(role: 'captain', enableCashEarnings: true,
      baseUri: Uri.parse('https://api.test'), vault: _Vault(session),
      transport: MockClient((r) async {
        calls.add('${r.method} ${r.url.path}');
        expect(r.headers['authorization'], 'Bearer earnings-live-token');
        if (r.url.path == '/api/v1/auth/logout') return http.Response('', 204);
        expect(r.method, 'GET');
        expect(r.url.path, '/api/v1/earnings');
        expect(r.url.queryParameters, isEmpty);
        return http.Response(jsonEncode(earnings.toJson()), 200,
          headers: {'content-type': 'application/json; charset=utf-8'});
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens,
      start: 44, home: 8, dependencies: deps));
    await _until(tester, () => find.text('120 ر.ي').evaluate().isNotEmpty);
    expect(find.byKey(const ValueKey('screen-8')), findsOneWidget);
    expect(find.text('15 ديسمبر — 16 ديسمبر'), findsOneWidget);
    expect(find.text('3:10'), findsOneWidget);
    expect(find.text('YER 86,400'), findsNothing);
    expect(find.text('↑ 12% عن الأسبوع الماضي'), findsNothing);
    expect(find.text('38.5'), findsNothing);
    expect(tester.getSize(find.byKey(const ValueKey('earnings-bar-0'))).height, closeTo(52.5, .01));
    expect(tester.getSize(find.byKey(const ValueKey('earnings-bar-1'))).height, closeTo(105, .01));
    expect(tester.getSize(find.byKey(const ValueKey('earnings-bar-2'))).height, 0);
    expect(calls, ['GET /api/v1/earnings']);
    await tester.runAsync(() async { await deps.auth.logout(); });
    await tester.pumpAndSettle();
    expect(find.text('120 ر.ي'), findsNothing);
    expect(calls.last, 'POST /api/v1/auth/logout');
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('disabled C08 never shows Figma sample earnings or calls planned API',
      (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final session = Session(accessToken: 'disabled-earnings-token', refreshToken: 'refresh',
      expiresAt: DateTime.now().toUtc().add(const Duration(hours: 1)),
      actorId: _actor, role: 'captain', permissions: const []);
    var calls = 0;
    final deps = AppDependencies(role: 'captain', enableCashEarnings: false,
      baseUri: Uri.parse('https://api.test'), vault: _Vault(session),
      transport: MockClient((r) async {
        calls++;
        return http.Response('', 503);
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens,
      start: 44, home: 8, dependencies: deps));
    await _until(tester, () => find.byKey(const ValueKey('screen-8')).evaluate().isNotEmpty);
    await tester.pumpAndSettle();
    expect(find.text('الأرباح غير متاحة'), findsOneWidget);
    expect(find.text('YER 86,400'), findsNothing);
    expect(tester.getSize(find.byKey(const ValueKey('earnings-bar-5'))).height, 0);
    expect(calls, 0);
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
