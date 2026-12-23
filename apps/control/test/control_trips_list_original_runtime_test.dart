import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'control_audit_original_runtime_test.dart' show settle;
import 'control_trip_original_runtime_test.dart' show actualTrip, controlSession, permissions;
import 'original_runtime_test.dart' show MemoryVault, jsonResponse;

String tripIdOf(int n) => '${n.toString().padLeft(8, '0')}-5555-4555-8555-555555555555';

/// Trip [n] of the list, booked [n] minutes after the first one.
Trip tripOf(int n) {
  final base = actualTrip(), at = DateTime.utc(2026, 12, 1).add(Duration(minutes: n));
  return Trip.fromJson({
    ...base.toJson(),
    'id': tripIdOf(n),
    'referenceNumber': 'NU-${tripIdOf(n).replaceAll('-', '')}',
    'bookedAt': at.toIso8601String(),
    'updatedAt': at.toIso8601String(),
    'rider': {...base.rider.toJson(), 'displayName': n.isEven ? 'هدى علي' : 'سالم ناصر'},
  });
}

/// Sixty trips, newest first, as the server holds them.
final trips = [for (var n = 60; n >= 1; n--) tripOf(n)];

/// The server's reading of a list query: words over the rider's name, a state, and a cursor after a trip.
TripPage served(Map<String, String> q) {
  final words = q['query'], status = q['status'];
  final hits = [
    for (final t in trips)
      if ((words == null || t.rider.displayName.contains(words)) && (status == null || t.status == status)) t,
  ];
  final after = q['cursor'], limit = int.parse(q['limit'] ?? '25');
  final from = after == null ? 0 : hits.indexWhere((t) => t.id.replaceAll('-', '') == after) + 1;
  final page = hits.skip(from).take(limit).toList();
  final more = from + limit < hits.length;
  return TripPage(items: page, nextCursor: more ? page.last.id.replaceAll('-', '') : null);
}

void main() {
  Future<List<Uri>> open(WidgetTester tester) async {
    final reads = <Uri>[];
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(
      role: 'control',
      enableControlTripRead: true,
      baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = controlSession(permissions),
      transport: MockClient((r) async {
        reads.add(r.url);
        if (r.url.path == '/api/v1/trips') return jsonResponse(served(r.url.queryParameters).toJson());
        return jsonResponse(trips.firstWhere((t) => r.url.path.endsWith(t.id)).toJson());
      }),
    );
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 3, dependencies: deps));
    await settle(tester);
    return reads;
  }

  final list = find.descendant(of: find.byKey(const ValueKey('trips-list')), matching: find.byType(Scrollable));
  List<Map<String, String>> lists(List<Uri> reads) => [
    for (final r in reads)
      if (r.path == '/api/v1/trips') r.queryParameters,
  ];
  Future<void> toEnd(WidgetTester tester) async {
    for (var i = 0; i < 40 && find.byKey(const ValueKey('trips-end')).evaluate().isEmpty; i++) {
      await tester.drag(list, const Offset(0, -600));
      await settle(tester);
    }
  }

  Future<void> typed(WidgetTester tester, String text) async {
    await tester.enterText(find.byKey(const ValueKey('trips-search')), text);
    await tester.pump(const Duration(milliseconds: 500));
    await settle(tester);
  }

  Future<void> press(WidgetTester tester, String key) async {
    await tester.tap(find.byKey(ValueKey(key)));
    await settle(tester);
  }

  testWidgets('original 3 scrolls through every trip and comes back to the same place', (tester) async {
    final reads = await open(tester);
    expect(find.byKey(const ValueKey('screen-3')), findsOneWidget);
    expect(lists(reads), [
      {'limit': '25'},
    ]);
    // The first rows keep the ids of the drawn rows, the others their trip.
    expect(find.byKey(const ValueKey('control-03-fig-19:2208')), findsOneWidget);
    expect(find.text('#NU-1048 • جارية'), findsNothing);
    await toEnd(tester);
    expect(lists(reads).map((q) => q['cursor']), [null, trips[24].id.replaceAll('-', ''), trips[49].id.replaceAll('-', '')]);
    expect(find.text('نهاية القائمة • 60 رحلة'), findsOneWidget);
    final deep = trips[55];
    await press(tester, 'trips-row-${deep.id}');
    expect(find.byKey(const ValueKey('screen-4')), findsOneWidget);
    // A trip booked while this one was open.
    final newer = tripOf(61);
    trips.insert(0, newer);
    addTearDown(() => trips.remove(newer));
    await press(tester, 'control-04-fig-19:2527');
    expect(find.byKey(const ValueKey('screen-3')), findsOneWidget);
    // The newest page was asked again; the newer trip is above, and the rows in view stayed.
    expect(lists(reads).last, {'limit': '25'});
    expect(find.byKey(ValueKey('trips-row-${deep.id}')), findsOneWidget);
    expect(find.text('نهاية القائمة • 61 رحلة'), findsOneWidget);
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('the search is asked of the server, kept by the drawn choices, and can be cleared', (tester) async {
    final reads = await open(tester);
    await typed(tester, 'سالم');
    expect(lists(reads).last, {'limit': '25', 'query': 'سالم'});
    await toEnd(tester);
    expect(find.text('نهاية القائمة • 30 رحلة'), findsOneWidget);
    // A drawn choice narrows the same search.
    await press(tester, 'control-03-running');
    expect(lists(reads).last, {'limit': '25', 'status': 'inProgress', 'query': 'سالم'});
    expect(find.text('لا توجد رحلات تطابق البحث أو التصفية'), findsOneWidget);
    await press(tester, 'trips-message-action');
    expect(lists(reads).last, {'limit': '25'});
    expect(find.byKey(const ValueKey('control-03-fig-19:2208')), findsOneWidget);
    expect(tester.widget<TextField>(find.byKey(const ValueKey('trips-search'))).controller!.text, '');
    await typed(tester, 'هدى');
    await press(tester, 'trips-search-clear');
    expect(lists(reads).last, {'limit': '25'});
    // A single letter is not a search yet.
    await typed(tester, 'س');
    expect(lists(reads).last, {'limit': '25'});
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
