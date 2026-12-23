import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, jsonResponse, tapKey;
import 'control_trip_original_runtime_test.dart' show controlSession, ready;

String id(int n) => '3000000$n-1111-4111-8111-111111111111';
Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
Finder input(String key) => find.byKey(ValueKey('design-field-$key'));
const save = 'control-37-fig-32:2888', add = 'control-12-fig-19:2270', firstRow = 'control-12-fig-19:2264';
const square = [GeoPoint(latitude: 15.3, longitude: 44.2), GeoPoint(latitude: 15.3, longitude: 44.3), GeoPoint(latitude: 15.4, longitude: 44.3)];
const permissions = ['map-01.listZones', 'map-01.createZone', 'map-01.updateZone', 'map-01.requestZoneApproval', 'map-01.listZoneRequests', 'map-01.getFleetSnapshot'];

/// A notice shown during real asynchronous work has a real timer.
Future<void> close(WidgetTester tester) async {
  ScaffoldMessenger.of(tester.element(find.byType(Scaffold).first)).clearSnackBars();
  await tester.pumpAndSettle();
  await tester.pumpWidget(const SizedBox());
}

void main() {
  late List<http.Request> sent;
  late List<ZoneProposal> waiting;
  var fleetReads = 0, failFleet = false;
  Zone zone(int n, {bool enabled = true}) => Zone(id: id(n), name: 'منطقة $n', polygon: square, enabled: enabled, version: 4, cityId: id(7), priceMultiplierBasisPoints: 10000);

  Future<void> open(WidgetTester tester, {int home = 12, List<String> may = permissions}) async {
    sent = [];
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control', enableZones: true, baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = controlSession(may),
      transport: MockClient((r) async {
        if (r.method != 'GET') {
          sent.add(r);
          if (r.url.path.endsWith('/approval-requests')) {
            return jsonResponse(Approval(id: id(9), actionType: 'updateZone', resourceId: id(1), requesterId: id(8), status: 'pending', version: 1,
              commandDigest: 'b' * 64, expiresAt: DateTime.now().toUtc().add(const Duration(days: 3)), resourceVersion: 4).toJson());
          }
          final body = ZoneInput.fromJson(jsonDecode(r.body) as Map<String, dynamic>);
          waiting = [];
          return jsonResponse(Zone(id: r.method == 'PUT' ? id(1) : id(5), name: body.name, polygon: body.polygon, enabled: body.enabled,
              version: r.method == 'PUT' ? 5 : 1, cityId: body.cityId, priceMultiplierBasisPoints: 10000).toJson());
        }
        return switch (r.url.path) {
          '/api/v1/zones' => jsonResponse(ZonePage(items: [zone(1), zone(2), zone(3, enabled: false), zone(4)]).toJson()),
          '/api/v1/zones/approval-requests' => jsonResponse(ZoneProposalPage(items: waiting).toJson()),
          '/api/v1/cities' => jsonResponse(CityPage(items: [City(id: id(7), name: 'صنعاء', enabled: true)]).toJson()),
          '/api/v1/fleet/snapshot' => () {
            fleetReads++;
            if (failFleet) return http.Response('{}', 500);
            return jsonResponse(FleetSnapshot(available: 5, busy: 2, offline: 9, observedAt: DateTime.now().toUtc(), zones: [
              ZoneDemand(zoneId: id(2), zoneName: 'منطقة 2', demand: 'low', availableCaptains: 4, pendingTrips: 0),
              ZoneDemand(zoneId: id(1), zoneName: 'منطقة 1', demand: 'high', availableCaptains: 1, pendingTrips: 3)]).toJson());
          }(),
          _ => http.Response('{}', 404),
        };
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: home, dependencies: deps));
    await ready(tester, screen(home));
  }
  setUp(() { waiting = []; fleetReads = 0; failFleet = false; });

  testWidgets('original 2 shows the live fleet and never keeps old figures', (tester) async {
    await open(tester, home: 2);
    await ready(tester, find.text('5 متاح • 2 في رحلة • 9 غير متصل'));
    expect(find.text('منطقة 1: طلب مرتفع • منطقة 2: طلب منخفض'), findsOneWidget);
    expect(find.textContaining('386'), findsNothing);
    final before = fleetReads;
    failFleet = true;
    await tester.pump(const Duration(seconds: 31)); await tester.pump();
    expect(fleetReads, before + 1);
    for (var i = 0; i < 50 && find.text('غير متاح').evaluate().isEmpty; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20))); await tester.pump();
    }
    expect(find.text('غير متاح'), findsNWidgets(2));
    expect(find.text('5 متاح • 2 في رحلة • 9 غير متصل'), findsNothing);
    await close(tester);
  });

  testWidgets('original 12 lists zones and 37 proposes a reviewed change', (tester) async {
    await open(tester);
    await ready(tester, find.text('منطقة 1'));
    await ready(tester, find.text('مفعلة • طلب مرتفع'));
    expect(find.text('متوقفة'), findsOneWidget);
    expect(find.text('السبعين'), findsNothing);
    await tester.fling(screen(12), const Offset(0, -300), 1000); await tester.pumpAndSettle();
    expect(find.text('منطقة 4'), findsOneWidget);
    expect(find.text('منطقة 1'), findsNothing);
    await tester.fling(screen(12), const Offset(0, 300), 1000); await tester.pumpAndSettle();
    await tapKey(tester, firstRow); await ready(tester, screen(37));
    expect(find.text('صنعاء'), findsOneWidget);
    await tester.enterText(input('zone-name'), 'وسط المدينة');
    await tapKey(tester, 'zone-status'); await ready(tester, find.widgetWithText(ListTile, 'متوقفة'));
    await tester.tap(find.widgetWithText(ListTile, 'متوقفة')); await tester.pumpAndSettle();
    await tapKey(tester, save);
    await ready(tester, find.text('الاسم: من منطقة 1 إلى وسط المدينة'));
    expect(find.text('إيقاف المنطقة عن الحجوزات الجديدة'), findsOneWidget);
    expect(sent, isEmpty);
    await tester.tap(find.byKey(const ValueKey('change-send'))); await ready(tester, screen(12));
    final body = jsonDecode(sent.single.body) as Map;
    expect((body['zoneId'], body['zoneVersion'], body['input']['name'], body['input']['enabled'], (body['input']['polygon'] as List).length), (id(1), 4, 'وسط المدينة', false, 3));
    expect(tester.takeException(), isNull);
    await close(tester);
  });

  testWidgets('a new zone needs a usable boundary first', (tester) async {
    await open(tester);
    await ready(tester, find.text('منطقة 1'));
    await tapKey(tester, add); await ready(tester, screen(37));
    await tapKey(tester, save);
    await ready(tester, find.text('أدخل اسم المنطقة ومدينتها'));
    expect(find.byType(AlertDialog), findsNothing);
    await tester.enterText(input('zone-name'), 'ذ');
    await tapKey(tester, save);
    await ready(tester, find.text('اسم المنطقة قصير. اكتب حرفين على الأقل'));
    await tester.enterText(input('zone-name'), ' منطقة 1 ');
    await tapKey(tester, save);
    await ready(tester, find.text('توجد منطقة بهذا الاسم في المدينة. اختر اسمًا آخر'));
    expect(find.byType(AlertDialog), findsNothing);
    await tester.enterText(input('zone-name'), 'ذمار');
    Future<void> paste(String text) async {
      await tapKey(tester, save); await ready(tester, find.byKey(const ValueKey('change-value')));
      await tester.enterText(find.byKey(const ValueKey('change-value')), text);
      await tester.tap(find.byKey(const ValueKey('change-next'))); await tester.pumpAndSettle();
    }
    await paste('14.5, 44.4\n14.6, 44.4');
    await ready(tester, find.textContaining('الحدود غير صالحة'));
    expect(find.byType(AlertDialog), findsNothing);
    await paste('١٤٫٥، ٤٤٫٤\n14.6, 44.4\n14.6, 44.5\n14.5, 44.5');
    await ready(tester, find.textContaining('الحدود: 4 نقاط (11'));
    expect(find.text('المدينة: صنعاء'), findsOneWidget);
    expect(find.text('تبدأ بنسخة من أسعار المدينة الحالية'), findsOneWidget);
    await tester.tap(find.byKey(const ValueKey('change-send'))); await ready(tester, screen(12));
    final body = jsonDecode(sent.single.body) as Map;
    expect(body.containsKey('zoneId'), isFalse);
    expect(body['input']['polygon'][0], {'latitude': 14.5, 'longitude': 44.4});
    await close(tester);
  });

  testWidgets('a colleague approves exactly the proposed zone', (tester) async {
    waiting = [ZoneProposal(id: id(6), requesterId: id(8), requesterName: 'سالم', expiresAt: DateTime.now().toUtc().add(const Duration(days: 2)),
      input: ZoneInput(name: 'ذمار', polygon: square, enabled: true, cityId: id(7), priceMultiplierBasisPoints: 10000))];
    await open(tester);
    await ready(tester, find.text('منطقة جديدة بانتظار الاعتماد'));
    await tapKey(tester, firstRow); await ready(tester, screen(37));
    expect(find.byType(TextField), findsNothing);
    await tapKey(tester, save); await ready(tester, find.text('اقترحه: سالم'));
    await tester.tap(find.byKey(const ValueKey('change-approve'))); await ready(tester, screen(49));
    expect((sent.single.method, sent.single.url.path, sent.single.headers['idempotency-key']), ('POST', '/api/v1/zones', id(6).replaceAll('-', '')));
    await tapKey(tester, nuqlaScreens[49]!.actions.firstWhere((a) => a.target != null).id); await ready(tester, screen(12));
    await close(tester);
  });

  testWidgets('staff without permission cannot add or change a zone', (tester) async {
    await open(tester, may: ['map-01.listZones']);
    await ready(tester, find.text('منطقة 1'));
    await tapKey(tester, add);
    expect(screen(12), findsOneWidget);
    await tapKey(tester, firstRow); await ready(tester, screen(37));
    expect(find.text('غير متاح للتعديل'), findsOneWidget);
    await tapKey(tester, save);
    expect(sent, isEmpty);
    await close(tester);
  });
}
