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

Finder screen(int n) => find.byKey(ValueKey('screen-$n'));

void main() {
  late List<http.Request> sent;
  late SecurityPolicy policy;
  var lose = false;

  Future<void> open(WidgetTester tester, List<String> grants) async {
    sent = []; lose = false;
    policy = const SecurityPolicy(staffMfaRequired: true, sessionMinutes: 30, maxLoginAttempts: 5, financialApprovalRequired: true, version: 1);
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control', enableSystemMonitoring: true, baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = controlSession(grants),
      transport: MockClient((r) async {
        switch (r.url.path) {
          case '/api/v1/system/status':
            return jsonResponse(SystemStatus(status: 'degraded', checkedAt: DateTime.utc(2026, 12, 17), pendingJobs: 7,
              lastIncidentSummary: 'خدمة المواقع • 17/12 05:03 • ما زالت متعثرة', services: const [
                ServiceStatus(serviceName: 'booking', status: 'healthy'), ServiceStatus(serviceName: 'maps', status: 'degraded'),
                ServiceStatus(serviceName: 'payments', status: 'unavailable'), ServiceStatus(serviceName: 'push', status: 'unavailable'),
                ServiceStatus(serviceName: 'sms', status: 'healthy')]).toJson());
          case '/api/v1/security/policy':
            if (r.method == 'GET') return jsonResponse(policy.toJson());
            sent.add(r);
            if (policy.version == 1) policy = SecurityPolicy.fromJson({...jsonDecode(r.body) as Map<String, dynamic>, 'version': 2});
            if (lose) { lose = false; throw http.ClientException('lost'); }
            return jsonResponse(policy.toJson());
        }
        return http.Response('', 503);
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 26, dependencies: deps));
    await ready(tester, screen(26));
    await tapKey(tester, 'control-26-fig-32:2812');
    await ready(tester, screen(25));
  }
  Future<void> choose(WidgetTester tester, String action, String option) async {
    await tapKey(tester, action);
    await ready(tester, find.widgetWithText(ListTile, option));
    await tester.tap(find.widgetWithText(ListTile, option)); await tester.pumpAndSettle();
  }

  testWidgets('original 47 shows the real state of every service', (tester) async {
    await open(tester, ['adm-02.systemStatus']);
    await tapKey(tester, 'control-25-fig-19:2366'); await ready(tester, screen(47));
    await ready(tester, find.text('متعثرة جزئيًا'));
    for (final text in ['متاحة', 'غير مفعّل بعد', 'رسائل التحقق متاحة • إشعارات الهاتف متوقفة', 'بانتظار التنفيذ: 7 مهام', 'خدمة المواقع • 17/12 05:03 • ما زالت متعثرة']) {
      expect(find.text(text), findsOneWidget);
    }
    expect(find.text('24 مهمة'), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 66 saves the limits once and keeps the fixed protections', (tester) async {
    await open(tester, ['id-02.getSecurityPolicy', 'id-02.updateSecurityPolicy']);
    await tapKey(tester, 'control-25-fig-32:2868'); await ready(tester, screen(66));
    await ready(tester, find.text('30 دقيقة'));
    await tapKey(tester, 'security-mfa');
    await ready(tester, find.textContaining('لا يمكن إيقافها'));
    await choose(tester, 'security-session', 'ساعتان');
    await choose(tester, 'security-attempts', '3');
    Future<void> save() async {
      await tapKey(tester, 'control-66-fig-32:2936');
      await ready(tester, find.byKey(const ValueKey('change-save')));
      await tester.tap(find.byKey(const ValueKey('change-save')));
    }
    lose = true;
    await save();
    await ready(tester, find.textContaining('تعذّر الاتصال'));
    await save();
    await ready(tester, screen(49));
    expect(sent, hasLength(2));
    expect(sent.first.headers['idempotency-key'], sent.last.headers['idempotency-key']);
    expect(jsonDecode(sent.last.body), {'staffMfaRequired': true, 'sessionMinutes': 120, 'maxLoginAttempts': 3, 'financialApprovalRequired': true});
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 66 is read-only without the change permission', (tester) async {
    await open(tester, ['id-02.getSecurityPolicy']);
    await tapKey(tester, 'control-25-fig-32:2868'); await ready(tester, find.text('30 دقيقة'));
    await tapKey(tester, 'security-session');
    await ready(tester, find.textContaining('ليست لديك صلاحية'));
    expect(sent, isEmpty);
    await tester.pumpWidget(const SizedBox());
  });
}
