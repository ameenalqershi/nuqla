import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, address, jsonResponse, placeId, session, tapKey;

/// The two saved-place rows of the original rider 21 never show dashes for a place that is not there.
void main() {
  Future<void> open(WidgetTester tester, List<SavedPlace> saved) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'rider', baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session(),
      transport: MockClient((r) async => switch (r.url.path) {
        '/api/v1/me/places' => jsonResponse({'items': saved.map((p) => p.toJson()).toList()}),
        _ => jsonResponse(const TripPage(items: []).toJson()),
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'rider', screens: nuqlaScreens, start: 21, home: 21, dependencies: deps));
    for (var i = 0; i < 20; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
      await tester.pump(const Duration(milliseconds: 20));
    }
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('screen-21')), findsOneWidget);
  }

  testWidgets('one saved place leaves the second row empty', (tester) async {
    await open(tester, [SavedPlace(id: placeId, kind: 'other', label: 'بيت أهلي', address: address, version: 1)]);
    expect(find.text('بيت أهلي'), findsOneWidget);
    expect(find.text('—'), findsNothing);
  });

  testWidgets('home takes the rider there from the first screen and from the search, and the list still edits it', (tester) async {
    final asked = <String>[];
    final home = SavedPlace(id: placeId, kind: 'home', label: 'المنزل', address: address, version: 1);
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'rider', baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session(),
      riderFareQualification: RiderFareQualification(
        economyCategoryId: '55555555-5555-4555-8555-555555555555',
        taxiCategoryId: '66666666-6666-4666-8666-666666666666',
        familyCategoryId: '77777777-7777-4777-8777-777777777777',
        confirmedPickup: (_) async => const Address(id: '88888888-8888-4888-8888-888888888888', label: 'الانطلاق',
          formattedAddress: 'الانطلاق', point: GeoPoint(latitude: 15.34, longitude: 44.21)),
      ),
      transport: MockClient((r) async {
        if (r.url.path == '/api/v1/me/places') return jsonResponse({'items': [home.toJson()]});
        if (r.url.path == '/api/v1/fare-quotes/options') {
          asked.add((jsonDecode(r.body) as Map)['destination']['id'] as String);
          return jsonResponse(const FareOptions(quotes: []).toJson());
        }
        return jsonResponse(const TripPage(items: []).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'rider', screens: nuqlaScreens, start: 1, home: 2, dependencies: deps));
    Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
    Future<void> until(int n) async {
      for (var i = 0; i < 60 && screen(n).evaluate().isEmpty; i++) {
        await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
        await tester.pump(const Duration(milliseconds: 20));
      }
      await tester.pumpAndSettle();
      expect(screen(n), findsOneWidget);
    }
    Future<void> press(int from, int target) async {
      final action = nuqlaScreens[from]!.actions.firstWhere((a) => a.target == target);
      await tapKey(tester, action.id);
    }

    await until(2);
    await press(2, 14);
    await until(42);
    expect(asked, [address.id]);
    Navigator.of(tester.element(screen(42))).pop();
    await until(2);
    await press(2, 3);
    await until(3);
    await press(3, 14);
    await until(42);
    expect(asked, [address.id, address.id]);
    Navigator.of(tester.element(screen(42))).pop();
    await until(3);
    // From «where to» a saved place is a destination as well.
    await press(3, 21);
    await until(21);
    await tapKey(tester, 'design-saved-0');
    await until(42);
    expect(asked, hasLength(3));
    // From the menu the same row opens the place itself.
    Navigator.of(tester.element(screen(42))).popUntil((r) => r.isFirst);
    await until(2);
    await press(2, 31);
    await until(31);
    await press(31, 21);
    await until(21);
    await tapKey(tester, 'design-saved-0');
    await until(14);
    expect(asked, hasLength(3));
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
