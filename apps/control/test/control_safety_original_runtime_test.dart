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
const all = ['saf-01.listIncidents', 'saf-01.getIncident', 'saf-01.resolveIncident', 'saf-01.assignIncident', 'saf-01.getSafetySummary', 'id-02.listStaff'];

void main() {
  late List<http.Request> sent;
  late Map<String, Object?> stored;
  var conflict = false;
  Future<void> open(WidgetTester tester, {List<String> grants = all, int home = 20, Duration interval = const Duration(hours: 1)}) async {
    sent = [];
    stored = Incident(id: id(1), status: 'open', category: 'sos', createdAt: DateTime.utc(2026, 12, 1), version: 2, referenceNumber: 'S-7',
      updatedAt: DateTime.utc(2026, 12, 1, 9), description: 'طلب مساعدة', contactRole: 'captain', contactName: 'سالم', contactPhone: '+967770000002',
      tripReference: 'NU-REAL', location: const GeoPoint(latitude: 15.3, longitude: 44.2)).toJson();
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control', enableSafety: true, safetyAlertInterval: interval, baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = controlSession(grants),
      transport: MockClient((r) async {
        final path = r.url.path.replaceFirst('/api/v1', '');
        if (path == '/incidents/summary') return jsonResponse(const SafetySummary(activeSos: 1, routeDeviationAlerts: 0, suspectedFraud: 0).toJson());
        if (path == '/incidents') {
          final open = stored['status'] != 'resolved' && r.url.queryParameters['category'] != 'routeDeviation';
          return jsonResponse(IncidentPage(items: [if (open) Incident.fromJson(stored)]).toJson());
        }
        if (path == '/staff') return jsonResponse(StaffPage(items: [Staff(id: id(5), name: 'منى', username: 'm@example.test', roleId: id(6),
          active: true, permissions: const ['saf-01.resolveIncident'], version: 1)]).toJson());
        if (r.method == 'GET') return jsonResponse(stored);
        sent.add(r);
        if (conflict) { conflict = false; stored['version'] = 3; return http.Response(jsonEncode({'title': 'تغيرت البيانات', 'status': 412, 'code': 'version_conflict', 'traceId': 't'}), 412, headers: {'content-type': 'application/problem+json; charset=utf-8'}); }
        final body = jsonDecode(r.body) as Map;
        stored['version'] = (stored['version']! as int) + 1;
        stored['status'] = body['decision'] == 'resolve' ? 'resolved' : 'investigating';
        stored['assignedStaffId'] = id(5); stored['assignedStaffName'] = 'منى';
        return jsonResponse(stored);
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: home, dependencies: deps));
    await ready(tester, screen(home));
  }

  testWidgets('original 20, 21 and 63 carry one report from alert to decision', (tester) async {
    await open(tester);
    await ready(tester, find.text('بلاغ نشط واحد'));
    expect(find.text('لا توجد تنبيهات'), findsOneWidget);
    expect(find.text('5 للمراجعة'), findsNothing);
    await tapKey(tester, 'control-20-fig-19:2328');
    await ready(tester, find.text('لا توجد بلاغات نشطة'));
    await tapKey(tester, 'control-20-fig-19:2326');
    await ready(tester, screen(21));
    for (final text in ['بلاغ S-7 • جديد', 'بلاغ طوارئ', 'NU-REAL', 'التواصل مع الكابتن', '\u2066+967770000002\u2069', 'لم يُعيَّن بعد']) {
      expect(find.text(text), findsOneWidget);
    }
    expect(find.text('NU-1048'), findsNothing);
    await tapKey(tester, 'safety-details');
    await ready(tester, find.textContaining('15.30000, 44.20000'));
    await tester.tap(find.text('إغلاق')); await tester.pumpAndSettle();
    await tapKey(tester, 'safety-assign');
    await ready(tester, find.text('منى'));
    await tester.tap(find.text('منى'));
    await ready(tester, find.text('بلاغ S-7 • قيد المتابعة'));
    expect(sent.single.headers['if-match'], '"2"');
    await tester.pump(const Duration(seconds: 5)); await tester.pumpAndSettle();

    await tapKey(tester, 'control-21-local-1-63-20-700');
    await ready(tester, screen(63));
    await tapKey(tester, 'control-63-fig-32:2930');
    expect(sent, hasLength(1));
    await tapKey(tester, 'safety-decision');
    await ready(tester, find.text('إغلاق: تمت المعالجة'));
    await tester.tap(find.text('إغلاق: تمت المعالجة')); await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const ValueKey('design-field-safety-notes')), 'الراكب بخير');
    await tester.pump(const Duration(seconds: 5)); await tester.pumpAndSettle();
    // Someone else changed it meanwhile: nothing is overwritten and the reason stays.
    conflict = true;
    await tapKey(tester, 'control-63-fig-32:2930');
    await ready(tester, find.byKey(const ValueKey('change-send')));
    await tester.tap(find.byKey(const ValueKey('change-send')));
    await ready(tester, screen(51));
    await tapKey(tester, 'control-51-fig-32:2900');
    await ready(tester, screen(63));
    expect(find.text('الراكب بخير'), findsOneWidget);
    await tapKey(tester, 'safety-decision');
    await ready(tester, find.text('إغلاق: تمت المعالجة'));
    await tester.tap(find.text('إغلاق: تمت المعالجة')); await tester.pumpAndSettle();
    await tapKey(tester, 'control-63-fig-32:2930');
    await ready(tester, find.byKey(const ValueKey('change-send')));
    await tester.tap(find.byKey(const ValueKey('change-send')));
    await ready(tester, find.text('بلاغ S-7 • مغلق'));
    expect(sent.last.headers['if-match'], '"3"');
    expect(jsonDecode(sent.last.body), {'decision': 'resolve', 'reasonCode': 'handled', 'notes': 'الراكب بخير', 'assignedStaffId': id(5)});
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a new report is announced once over another screen and opens', (tester) async {
    await open(tester, home: 26, interval: const Duration(seconds: 30));
    expect(find.byType(MaterialBanner), findsNothing);
    await tester.pump(const Duration(seconds: 31));
    await ready(tester, find.byKey(const ValueKey('safety-alert-open')));
    await tester.tap(find.text('لاحقًا')); await tester.pumpAndSettle();
    await tester.pump(const Duration(seconds: 31));
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 50)));
    await tester.pumpAndSettle();
    expect(find.byType(MaterialBanner), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('an alert goes away once its report is opened from the list', (tester) async {
    await open(tester, interval: const Duration(seconds: 30));
    await tester.pump(const Duration(seconds: 31));
    await ready(tester, find.byKey(const ValueKey('safety-alert-open')));
    await tapKey(tester, 'control-20-fig-19:2326');
    await ready(tester, screen(21));
    await ready(tester, find.text('بلاغ S-7 • جديد'));
    // The report arrived in real time, so the end of the closing is reported there too.
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
    expect(find.byType(MaterialBanner), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('staff without the permission see no reports', (tester) async {
    await open(tester, grants: ['trp-01.listTrips']);
    expect(find.text('بلاغ نشط واحد'), findsNothing);
    await tapKey(tester, 'control-20-fig-19:2326');
    await ready(tester, find.textContaining('البلاغات الأمنية خارج صلاحياتك'));
    expect(screen(21), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });
}
