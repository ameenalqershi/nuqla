import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, actor, session, jsonResponse, tapKey;
import 'support_original_runtime_test.dart' show until;

void main() {
  testWidgets('original 29 turns the homeward mode on and off with a real place', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    HomewardMode? home; var version = 4;
    final writes = <http.Request>[];
    final deps = AppDependencies(role: 'captain', enableCashCycle: true, enableHomeward: true, baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = session(),
      transport: MockClient((r) async {
        switch (r.url.path) {
          case '/api/v1/captains/me':
            return jsonResponse(Captain(id: actor, fullName: 'كابتن فعلي', phone: '+967777123456', status: 'approved', availability: 'online', version: version, homeward: home).toJson());
          case '/api/v1/locations/search':
            expect(jsonDecode(r.body), {'query': 'حدة'});
            return jsonResponse(AddressPage(items: [Address(id: actor, label: 'شارع حدة', formattedAddress: 'حدة، صنعاء', point: const GeoPoint(latitude: 15.31, longitude: 44.18))]).toJson());
          case '/api/v1/captains/me/homeward-mode':
            writes.add(r);
            expect(r.headers['if-match'], '"$version"');
            final mode = HomewardMode.fromJson(jsonDecode(r.body) as Map<String, dynamic>);
            home = mode.enabled ? mode : null; version++;
            return jsonResponse(mode.toJson());
        }
        return http.Response('', 503);
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: 53, dependencies: deps));
    await until(tester, find.byKey(const ValueKey('screen-53')));
    await tapKey(tester, 'captain-53-fig-32:2686');
    await until(tester, find.text('اختر وجهتك'));
    expect(find.text('18:00'), findsNothing);
    await tapKey(tester, 'captain-29-fig-32:2764');
    await until(tester, find.text('اختر وجهتك أولًا'));
    expect(writes, isEmpty);
    await tapKey(tester, 'homeward-place');
    await until(tester, find.byKey(const ValueKey('change-value')));
    await tester.enterText(find.byKey(const ValueKey('change-value')), 'حدة');
    await tester.tap(find.byKey(const ValueKey('change-next')));
    await until(tester, find.text('شارع حدة • حدة، صنعاء'));
    await tester.tap(find.text('شارع حدة • حدة، صنعاء'));
    await until(tester, find.text('شارع حدة'));
    await tapKey(tester, 'homeward-until');
    await until(tester, find.text('3 ساعات'));
    await tester.tap(find.text('3 ساعات')); await tester.pumpAndSettle();
    await tapKey(tester, 'captain-29-fig-32:2764');
    await until(tester, find.byKey(const ValueKey('screen-1')));
    final sent = HomewardMode.fromJson(jsonDecode(writes.single.body) as Map<String, dynamic>);
    expect((sent.enabled, sent.destination.latitude), (true, 15.31));
    expect(sent.until.difference(DateTime.now()).inMinutes, inInclusiveRange(178, 180));
    await until(tester, find.textContaining('وضع العودة حتى'));

    await tapKey(tester, 'captain-01-fig-32:2672');
    await until(tester, find.byKey(const ValueKey('screen-53')));
    await tapKey(tester, 'captain-53-fig-32:2686');
    await until(tester, find.text('إيقاف وضع العودة'));
    await tapKey(tester, 'captain-29-fig-32:2764');
    await until(tester, find.text('تفعيل وضع العودة'));
    expect(jsonDecode(writes.last.body)['enabled'], false);
    await tester.pumpWidget(const SizedBox());
  });
}
