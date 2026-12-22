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

const other = '99999999-9999-4999-8999-999999999999';
const captain = '33333333-3333-4333-8333-333333333333';
const proposal = 'e0000000-2222-4222-8222-222222222222';
final digest = 'd' * 64;
Money yer(int minor) => Money(minorUnits: minor, currency: 'YER');
String settlementId(int n) => '${'abc'[n]}0000000-2222-4222-8222-222222222222';
Finder screen(int n) => find.byKey(ValueKey('screen-$n'));

const all = ['fin-01.getFinancialDashboard', 'fin-01.listSettlements', 'fin-01.getSettlement', 'fin-01.requestSettlementApproval',
  'fin-01.decideSettlement', 'id-02.decideApproval', 'cap-01.listCaptains', 'cap-01.getCaptainById'];

void main() {
  late String me, status;
  late String? requester, method, reference;
  late List<http.Request> sent;
  late int failures;

  Settlement settlement([int n = 0]) => Settlement(id: settlementId(n), captainId: captain, captainName: 'سامي علي', gross: yer(100000), commission: yer(15000 + n),
    net: yer(85000), status: n > 0 ? 'pending' : status, version: n > 0 ? 1 : switch (status) { 'paid' => 3, 'approved' => 2, _ => 1 }, cashCollected: yer(100000),
    periodFrom: DateTime.utc(2026, 12, 4, 21), periodTo: DateTime.utc(2026, 12, 11, 21), referenceNumber: 'NU-S-$n',
    collectionMethod: method, externalReference: reference,
    pendingApproval: n > 0 || requester == null ? null : Approval(id: proposal, actionType: 'settlement', resourceId: settlementId(0), requesterId: requester!, status: 'pending',
      version: 1, commandDigest: digest, expiresAt: DateTime.now().toUtc().add(const Duration(hours: 5)), resourceVersion: 1));

  Future<void> open(WidgetTester tester, {List<String> permissions = all}) async {
    status = 'pending'; requester = method = reference = null; sent = []; failures = 0;
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final session = controlSession(permissions);
    me = session.actorId;
    final deps = AppDependencies(role: 'control', enableSettlements: true, enableControlCaptains: true, documentKindLabels: const {'id': 'الهوية'}, enableSupport: false, baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = session,
      transport: MockClient((r) async {
        final path = r.url.path;
        if (r.method == 'POST') {
          sent.add(r);
          if (failures > 0) { failures--; throw http.ClientException('lost'); }
          final body = jsonDecode(r.body) as Map;
          if (path.endsWith('/approval-requests')) { requester = me; return jsonResponse(settlement().pendingApproval!.toJson()); }
          if (path == '/api/v1/approvals/$proposal/decision') {
            expect(body['commandDigest'], digest);
            final waiting = settlement().pendingApproval!.toJson();
            requester = null; if (body['decision'] == 'approve') status = 'approved';
            return jsonResponse(waiting);
          }
          expect(path, '/api/v1/settlements/${settlementId(0)}/decision');
          status = 'paid'; method = body['collectionMethod'] as String; reference = body['externalReference'] as String;
          return jsonResponse(settlement().toJson());
        }
        if (path == '/api/v1/dashboard/financial') {
          return jsonResponse(FinancialDashboard(revenue: yer(184500), commission: yer(27675), cash: yer(184500), electronic: yer(0), cashBasisPoints: 10000,
            electronicBasisPoints: 0, daily: [for (var d = 11; d < 18; d++) DailyEarnings(day: '2026-12-$d', amount: yer(d == 14 ? 200000 : 50000), trips: 1, onlineMinutes: 0)],
            pendingSettlement: yer(status == 'paid' ? 15001 : 30001), paidSettlement: yer(status == 'paid' ? 15000 : 0), reconciliationMismatchCount: 0, failedPayments: 0, pendingRefunds: 0).toJson());
        }
        if (path == '/api/v1/settlements') {
          final paid = r.url.queryParameters['status'] == 'paid';
          if (r.url.queryParameters['captainId'] case final owner?) expect(owner, captain);
          final rows = [settlement(), settlement(1)].where((s) => (s.status == 'paid') == paid).toList();
          return jsonResponse(SettlementPage(items: rows).toJson());
        }
        if (path.startsWith('/api/v1/settlements/')) return jsonResponse(settlement(path.endsWith(settlementId(1)) ? 1 : 0).toJson());
        if (path == '/api/v1/captains') {
          return jsonResponse(const CaptainPage(items: [Captain(id: captain, fullName: 'سامي علي', phone: '+967700000001', status: 'approved', availability: 'online', version: 1)]).toJson());
        }
        if (path == '/api/v1/captains/$captain') {
          return jsonResponse(const Captain(id: captain, fullName: 'سامي علي', phone: '+967700000001', status: 'approved', availability: 'online', version: 1).toJson());
        }
        throw StateError('Unexpected $path');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 26, dependencies: deps));
    await ready(tester, screen(26));
  }
  Future<void> pick(WidgetTester tester, String option) async {
    final tile = find.ancestor(of: find.textContaining(option), matching: find.byType(ListTile));
    for (var i = 0; i < 50 && tile.evaluate().isEmpty; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10))); await tester.pump(const Duration(milliseconds: 50));
    }
    await tester.pumpAndSettle(); await tester.tap(tile.first); await tester.pumpAndSettle();
  }
  Future<void> openFirst(WidgetTester tester, {String row = 'control-15-fig-19:2286'}) async {
    await tapKey(tester, 'control-26-fig-19:2372'); await ready(tester, screen(28));
    await tapKey(tester, 'control-28-local-1-15-20-650'); await ready(tester, screen(15));
    await tapKey(tester, row); await pick(tester, '150 ر.ي'); await ready(tester, screen(33));
  }

  testWidgets('original 26, 28, 15, 33 and 48: ask, then a colleague approves, then the payment is recorded', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-26-fig-19:2372');
    await ready(tester, find.text('صافي العمولة 276.75 ر.ي'));
    expect(find.text('100%'), findsOneWidget); expect(find.text('إيراد آخر 7 أيام'), findsOneWidget);
    expect(find.textContaining('YER'), findsNothing);
    expect(tester.getSize(find.byKey(const ValueKey('report-bar-3'))).height, 105);
    await tapKey(tester, 'control-28-local-1-15-20-650');
    await ready(tester, find.text('300.01 ر.ي'));
    expect(find.text('لا توجد فروقات'), findsOneWidget); expect(find.text('طلب سحب #902'), findsNothing);
    await tapKey(tester, 'control-15-fig-19:2288');
    await ready(tester, find.text('لم تُسدد أي تسوية بعد'));
    await tapKey(tester, 'control-15-fig-19:2286'); await pick(tester, '150 ر.ي');
    await ready(tester, find.text('طلب الاعتماد'));
    expect(find.text('سامي علي'), findsOneWidget); expect(find.text('\u2066#A00000\u2069'), findsOneWidget);
    await tapKey(tester, 'control-33-fig-19:2400'); await ready(tester, screen(48));
    expect(find.text('طلب اعتماد تسوية'), findsOneWidget); expect(sent, isEmpty);
    await tapKey(tester, 'control-48-fig-32:2890'); await ready(tester, screen(55));
    expect(sent.single.url.path, '/api/v1/settlements/${settlementId(0)}/approval-requests');
    expect(jsonDecode(sent.single.body), {'decision': 'approve'});
    // Asking is not approving, and the page says which of the two happened.
    expect(find.text('أُرسل طلب الاعتماد'), findsNWidgets(2)); expect(find.text('تم اعتماد الإجراء'), findsNothing);
    Navigator.of(tester.element(screen(55))).pop(); await tester.pumpAndSettle();

    // The person who asked cannot approve.
    await tapKey(tester, 'control-15-fig-19:2286'); await pick(tester, '150 ر.ي');
    await ready(tester, find.text('بانتظار موظف آخر'));
    await tapKey(tester, 'control-33-fig-19:2400'); expect(screen(48), findsNothing);
    requester = other;
    Navigator.of(tester.element(screen(33))).pop(); await tester.pumpAndSettle();
    await tapKey(tester, 'control-15-fig-19:2286'); await pick(tester, '150 ر.ي');
    await ready(tester, find.text('مراجعة الاعتماد'));
    await tapKey(tester, 'control-33-fig-19:2400'); await pick(tester, 'اعتماد التسوية'); await ready(tester, screen(48));
    await tapKey(tester, 'control-48-fig-32:2890'); await ready(tester, screen(55));
    expect(jsonDecode(sent.last.body)['decision'], 'approve'); expect(find.text('تم اعتماد التسوية'), findsNWidgets(2));
    Navigator.of(tester.element(screen(55))).pop(); await tester.pumpAndSettle();

    await tapKey(tester, 'control-15-fig-19:2286'); await pick(tester, '150 ر.ي');
    await ready(tester, find.text('تسجيل السداد'));
    await tapKey(tester, 'control-33-fig-19:2400'); await pick(tester, 'محفظة إلكترونية');
    await ready(tester, find.byKey(const ValueKey('change-value')));
    await tester.enterText(find.byKey(const ValueKey('change-value')), ' TRX-77 ');
    await tester.tap(find.byKey(const ValueKey('change-next'))); await tester.pumpAndSettle();
    await ready(tester, find.text('محفظة إلكترونية • TRX-77'));
    expect(sent, hasLength(2));
    // A lost reply is sent again as the same payment.
    failures = 1;
    await tapKey(tester, 'control-48-fig-32:2890');
    expect(screen(48), findsOneWidget);
    await tapKey(tester, 'control-48-fig-32:2890'); await ready(tester, screen(55));
    expect(jsonDecode(sent.last.body), {'decision': 'approve', 'collectionMethod': 'wallet', 'externalReference': 'TRX-77'});
    expect(sent.last.headers['If-Match'], contains('2'));
    expect(sent.last.headers['Idempotency-Key'], sent[sent.length - 2].headers['Idempotency-Key']);
    Navigator.of(tester.element(screen(55))).pop(); await tester.pumpAndSettle();
    await tapKey(tester, 'control-15-fig-19:2288'); await pick(tester, '150 ر.ي');
    await ready(tester, find.text('تم السداد'));
    expect(find.text('TRX-77'), findsOneWidget);
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a refused request stays pending and can be asked for again', (tester) async {
    await open(tester); requester = other;
    await openFirst(tester);
    await tapKey(tester, 'control-33-fig-19:2400'); await pick(tester, 'رفض الطلب'); await ready(tester, find.text('رفض طلب الاعتماد'));
    await tapKey(tester, 'control-48-fig-32:2890'); await ready(tester, screen(55));
    expect(jsonDecode(sent.single.body)['decision'], 'reject'); expect(find.text('رُفض طلب الاعتماد'), findsNWidgets(2));
    Navigator.of(tester.element(screen(55))).pop(); await tester.pumpAndSettle();
    await tapKey(tester, 'control-15-fig-19:2286'); await pick(tester, '150 ر.ي');
    await ready(tester, find.text('طلب الاعتماد'));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 7 and 70 add up what one captain owes', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-26-fig-19:2368'); await ready(tester, screen(6));
    await tapKey(tester, 'control-06-fig-32:2820'); await ready(tester, find.text('سامي علي'));
    await tapKey(tester, 'control-67-fig-32:2938'); await ready(tester, screen(7));
    expect(find.text('كشف الحساب'), findsOneWidget);
    await tapKey(tester, 'control-07-fig-32:2850');
    for (var i = 0; i < 50 && find.text('300.01 ر.ي').evaluate().isEmpty; i++) { await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10))); await tester.pump(); }
    expect(find.text('300.01 ر.ي'), findsNWidgets(2));
    await tapKey(tester, 'control-70-fig-32:2954'); await pick(tester, '150.01'); await ready(tester, screen(33));
    expect(find.text('\u2066#B00000\u2069'), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('without permission no figure is asked for', (tester) async {
    await open(tester, permissions: const ['adm-01.getTripReport']);
    await tapKey(tester, 'control-26-fig-19:2372');
    expect(find.text('ليست لديك صلاحية عرض المالية'), findsOneWidget); expect(screen(28), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });
}
