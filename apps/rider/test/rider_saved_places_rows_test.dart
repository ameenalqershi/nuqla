import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, address, jsonResponse, placeId, session;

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
}
