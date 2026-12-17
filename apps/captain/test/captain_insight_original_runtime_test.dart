import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'dispatch_original_runtime_test.dart' show DispatchFixture;
import 'original_runtime_test.dart' show MemoryVault, session, jsonResponse;
import 'trip_recovery_original_runtime_test.dart' show MemoryCashJournal, MemoryCommandJournal, waitFor;

void main() {
  Money yer(int minor) => Money(minorUnits: minor, currency: 'YER');
  final to = DateTime.utc(2026, 12, 17, 12), from = DateTime.utc(2026, 12, 10, 21);
  Finder screen(int n) => find.byKey(ValueKey('screen-$n'));

  Future<void> open(WidgetTester tester, int home, Map<String, Object? Function()> answers, {bool trips = false}) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'captain', enableSettlements: true, enableCashCycle: trips, enableTripRecovery: trips,
      cashConfirmationJournal: trips ? MemoryCashJournal() : null, captainCommandJournal: trips ? MemoryCommandJournal() : null,
      baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session(),
      transport: MockClient((r) async {
        final status = r.url.queryParameters['status'];
        final answer = answers[status == null ? r.url.path : '${r.url.path}?$status']?.call();
        if (answer == null && status != null) return jsonResponse(const TripPage(items: []).toJson());
        return answer == null ? http.Response('', r.url.path.endsWith('last-shift') ? 404 : 503) : jsonResponse(answer as Map<String, dynamic>);
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: home, dependencies: deps));
  }
  Future<void> see(WidgetTester tester, String text) => waitFor(tester, () => find.text(text).evaluate().isNotEmpty);
  Map<String, dynamic> week({bool any = true}) => CaptainPerformance(todayTrips: any ? 8 : 0, todayNet: yer(any ? 1245000 : 0), from: from, to: to,
      daily: [for (var i = 11; i <= 17; i++) Metric(key: '2026-12-$i', value: any ? (i - 10).toDouble() : 0, unit: 'trips')],
      rating: any ? 4.9 : null, acceptanceBasisPoints: any ? 9412 : null, cancellationBasisPoints: any ? 210 : null, completionBasisPoints: any ? 9800 : null,
      acceptanceChangeBasisPoints: any ? 300 : null, cancellationChangeBasisPoints: any ? -50 : null).toJson();

  testWidgets('original 11 shows measured rates and one bar for each weekday', (tester) async {
    await open(tester, 11, {'/api/v1/captains/me/performance': week});
    await see(tester, '94.1%');
    for (final text in ['4.9', 'من 5', '↑ 3%', '2.1%', '↓ 0.5%', '98%', 'آخر 7 أيام', 'رحلاتك في آخر 7 أيام']) { expect(find.text(text), findsOneWidget, reason: text); }
    // 11 December 2026 is a Friday and 17 December a Thursday.
    double bar(int i) => tester.getSize(find.byKey(ValueKey('performance-bar-$i'))).height;
    expect(bar(6), closeTo(15, .1));
    expect(bar(0), closeTo(30, .1));
    expect(bar(5), closeTo(105, .1));
    expect(find.text('ممتاز'), findsNothing);
  });

  testWidgets('a new captain sees missing values, not zeros', (tester) async {
    await open(tester, 11, {'/api/v1/captains/me/performance': () => week(any: false)});
    await see(tester, 'لا تقييمات بعد');
    expect(find.text('لا طلبات بعد'), findsOneWidget);
    expect(find.text('0%'), findsNothing);
  });

  testWidgets('original 1 shows today and 21 the last finished shift', (tester) async {
    final answers = {'/api/v1/captains/me/performance': week,
      '/api/v1/captains/me/last-shift': () => ShiftSummary(tripCount: 12, onlineMinutes: 455, earnings: yer(950000), from: from, to: to).toJson()};
    await open(tester, 1, answers);
    await see(tester, '12450 ر.ي');
    expect(find.text('8 رحلات • 4.9 تقييم'), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
    await open(tester, 21, answers);
    await see(tester, '12 رحلة • 7 س 35 د • 9500 ر.ي');
    await tester.pumpWidget(const SizedBox());
    await open(tester, 21, const {});
    await see(tester, 'لا وردية سابقة بعد');
  });

  testWidgets('original 7 shows the commission and net of the finished trip', (tester) async {
    final trip = DispatchFixture().trip('completed', 5);
    await open(tester, 53, {
      '/api/v1/trips?completed': () => TripPage(items: [trip]).toJson(), '/api/v1/trips/${trip.id}': trip.toJson,
      '/api/v1/trips/${trip.id}/financial-summary': () => TripFinancialSummary(tripId: trip.id, fare: yer(167500), commission: yer(20900), netEarnings: yer(146600),
          cashCollected: yer(0), distanceMeters: 7100, durationSeconds: 1100).toJson(),
    }, trips: true);
    await waitFor(tester, () => screen(7).evaluate().isNotEmpty);
    await see(tester, '1466 ر.ي');
    expect(find.text('209 ر.ي'), findsOneWidget);
    expect(find.text('غير متاح'), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });
}
