import 'dart:async';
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

Money yer(int rials) => Money(minorUnits: rials * 100, currency: 'YER');
String id(int n) => '${n}0000000-2222-4222-8222-222222222222';
Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
const all = ['fin-01.getFinancialDashboard', 'fin-01.listSettlements', 'fin-01.getSettlement', 'fin-01.listWithdrawals', 'fin-01.getWithdrawal', 'fin-01.decideWithdrawal',
  'fin-01.listReconciliations', 'fin-01.getReconciliation', 'fin-01.decideReconciliation', 'pay-02.getPaymentOperationsSummary', 'pay-02.listRefunds', 'pay-02.createRefund', 'pay-02.decideRefund',
  'pay-02.listPayments', 'pay-02.getPayment', 'pay-02.listPaymentProviders', 'pay-02.getPaymentProvider', 'pay-02.updatePaymentProvider'];

void main() {
  late List<http.Request> sent;
  late List<Refund> refunds;
  late String me, decided;
  Completer<void>? slow;

  /// Lets the figures of a screen arrive.
  Future<void> settle(WidgetTester tester) async {
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 150)));
    await tester.pumpAndSettle();
  }

  Future<void> open(WidgetTester tester, {int home = 28, List<String> may = all}) async {
    sent = []; decided = 'approved';
    final session = controlSession(may); me = session.actorId;
    final at = DateTime.utc(2026, 12, 17, 9);
    refunds = [Refund(id: id(1), paymentId: id(4), amount: yer(800), status: 'pending', version: 1, referenceNumber: 'RF-1', reasonCode: 'duplicate', refundMethod: 'original', requesterId: id(7)),
      Refund(id: id(2), paymentId: id(4), amount: yer(1250), status: 'pending', version: 1, referenceNumber: 'RF-2', reasonCode: 'trip_cancelled', refundMethod: 'wallet', requesterId: me),
      Refund(id: id(3), paymentId: id(4), amount: yer(90), status: 'rejected', version: 2, referenceNumber: 'RF-3', reasonCode: 'service', refundMethod: 'wallet', requesterId: id(7))];
    var match = Reconciliation(id: id(5), providerName: 'جوالي (تجريبي)', internalReference: 'TX-5', providerReference: 'SBX-5', internalAmount: yer(5000), providerAmount: yer(5000), status: 'matched', version: 1);
    var gate = PaymentProviderStatus(id: id(6), name: 'جوالي (تجريبي)', status: 'available', mode: 'sandbox', successBasisPoints: 9860, version: 1, enabled: true);
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control', enablePayments: true, enableSettlements: true, enableSystemMonitoring: true, baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session,
      transport: MockClient((r) async {
        final path = r.url.path.substring('/api/v1/'.length);
        if (r.method != 'GET') {
          sent.add(r);
          final body = jsonDecode(r.body) as Map<String, dynamic>;
          if (path == 'refunds') {
            final x = Refund(id: id(9), paymentId: body['paymentId'] as String, amount: Money.fromJson(body['amount'] as Map<String, dynamic>), status: 'pending', version: 1, referenceNumber: 'RF-9', reasonCode: body['reasonCode'] as String, refundMethod: body['refundMethod'] as String, requesterId: me);
            refunds.add(x); return jsonResponse(x.toJson());
          }
          expect(r.headers['if-match'], contains('1'));
          if (path.startsWith('refunds/')) { refunds[0] = Refund.fromJson(refunds[0].toJson()..['status'] = decided..['version'] = 2); return jsonResponse(refunds[0].toJson()); }
          if (path.startsWith('withdrawals/')) return jsonResponse(Withdrawal(id: id(8), amount: yer(10000), status: body['decision'] == 'approve' ? 'processing' : 'rejected', version: 2, referenceNumber: 'W-8').toJson());
          if (path.startsWith('reconciliations/')) { match = Reconciliation.fromJson(match.toJson()..['status'] = 'approved'..['version'] = 2); return jsonResponse(match.toJson()); }
          gate = PaymentProviderStatus.fromJson(gate.toJson()..['enabled'] = body['enabled']..['status'] = 'unavailable'..['version'] = 2); return jsonResponse(gate.toJson());
        }
        switch (path) {
          case 'payments/summary': return jsonResponse(PaymentOperationsSummary(providers: [ProviderPaymentSummary(providerName: 'جوالي (تجريبي)', amount: yer(120000), status: 'succeeded'), ProviderPaymentSummary(providerName: 'نقداً', amount: yer(560000), status: 'succeeded')], failedCount: 5, refundCount: 2).toJson());
          case 'refunds': return jsonResponse(RefundPage(items: refunds).toJson());
          case 'payments': return jsonResponse(PaymentIntentPage(items: [
            PaymentIntent(id: id(4), reference: 'TX-4', amount: yer(1000), status: 'succeeded', updatedAt: at, version: 1, providerName: 'جوالي (تجريبي)', kind: 'fare', tripId: id(3), refunded: yer(200)),
            PaymentIntent(id: id(5), reference: 'TX-5', amount: yer(5000), status: 'succeeded', updatedAt: at, version: 1, providerName: 'جوالي (تجريبي)', kind: 'topUp')]).toJson());
          case 'withdrawals': await slow?.future; return jsonResponse(WithdrawalPage(items: [Withdrawal(id: id(8), amount: yer(10000), status: 'pending', version: 1, referenceNumber: 'W-8', captainName: 'سامي علي', providerName: 'جيب (تجريبي)', maskedAccount: '•••• 567')]).toJson());
          case 'reconciliations': return jsonResponse(ReconciliationPage(items: [match]).toJson());
          case 'payment-providers': return jsonResponse(PaymentProviderStatusPage(items: [gate]).toJson());
        }
        return http.Response('{}', 404);
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: home, dependencies: deps));
    await ready(tester, screen(home));
    await settle(tester);
  }
  Future<void> pick(WidgetTester tester, String text) async {
    await ready(tester, find.textContaining(text));
    await tester.tap(find.textContaining(text)); await tester.pump();
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 80)));
    await tester.pumpAndSettle();
  }
  Future<void> close(WidgetTester tester) async {
    ScaffoldMessenger.of(tester.element(find.byType(Scaffold).first)).clearSnackBars(); await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  }

  testWidgets('a refund is decided by another person and waits for the provider', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-28-local-2-16-20-728'); await ready(tester, find.text('120,000 ر.ي • ناجحة'));
    expect(find.text('560,000 ر.ي'), findsOneWidget); expect(find.text('جيب'), findsNothing);
    expect(find.byKey(const ValueKey('control-16-fig-19:2296')), findsNothing);
    await tester.pumpAndSettle(); // shot 16
    await tapKey(tester, 'control-16-fig-19:2302'); await ready(tester, find.text('800 ر.ي • عملية مكررة'));
    expect(find.text('#RF-1002'), findsNothing);
    await tester.pumpAndSettle(); // shot 17
    await tapKey(tester, 'control-17-fig-19:2306'); await ready(tester, screen(34));
    await tapKey(tester, 'control-34-fig-19:2404'); await ready(tester, find.textContaining('يلزم قرار موظف آخر'));
    await tapKey(tester, 'control-34-fig-19:2587'); await ready(tester, screen(17));
    await tapKey(tester, 'control-17-fig-19:2304'); await ready(tester, screen(34));
    await tapKey(tester, 'control-34-fig-19:2404'); await pick(tester, 'اعتماد الاسترداد');
    await ready(tester, screen(48)); expect(find.text('اعتماد استرداد'), findsOneWidget); expect(sent, isEmpty);
    await tester.pumpAndSettle(); // shot 48
    await tapKey(tester, 'control-48-fig-32:2890'); await ready(tester, screen(56));
    expect(jsonDecode(sent.single.body), {'decision': 'approve'}); expect(find.text('#RF-1'), findsOneWidget);
    await tester.pumpAndSettle(); // shot 56
    await close(tester);
  });

  testWidgets('a new refund never exceeds what is left of a trip payment', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-28-local-2-16-20-728'); await ready(tester, find.text('اليوم: 5'));
    await tapKey(tester, 'control-16-fig-19:2302'); await ready(tester, screen(17));
    await settle(tester); await tapKey(tester, 'control-17-fig-19:2308'); await pick(tester, 'طلب استرداد جديد');
    await ready(tester, find.textContaining('أجرة رحلة')); expect(find.textContaining('شحن محفظة'), findsNothing);
    await pick(tester, 'أجرة رحلة');
    await ready(tester, screen(34)); expect(find.text('800 ر.ي'), findsOneWidget);
    await tapKey(tester, 'epay-back-amount'); await ready(tester, find.byKey(const ValueKey('change-value')));
    await tester.enterText(find.byKey(const ValueKey('change-value')), '801'); await tapKey(tester, 'change-next');
    await ready(tester, find.textContaining('لا يتجاوز'));
    await tapKey(tester, 'epay-back-amount'); await tester.enterText(find.byKey(const ValueKey('change-value')), '300'); await tapKey(tester, 'change-next');
    await tapKey(tester, 'control-34-fig-19:2404'); await ready(tester, find.text('اختر سبب الاسترداد'));
    await tapKey(tester, 'epay-back-reason'); await pick(tester, 'مبلغ غير صحيح');
    await tapKey(tester, 'epay-back-method'); await pick(tester, 'محفظة نقلة');
    ScaffoldMessenger.of(tester.element(screen(34))).clearSnackBars();
    await tester.pumpAndSettle(); // shot 34
    await tapKey(tester, 'control-34-fig-19:2404'); await ready(tester, screen(48));
    await tapKey(tester, 'control-48-fig-32:2890'); await ready(tester, screen(17));
    expect(jsonDecode(sent.single.body), {'paymentId': id(4), 'amount': yer(300).toJson(), 'reasonCode': 'wrong_amount', 'refundMethod': 'wallet'});
    await close(tester);
  });

  testWidgets('withdrawals, matching and a gateway are decided once on the original screens', (tester) async {
    await open(tester, home: 15);
    await ready(tester, find.text('بانتظار الاعتماد: 1')); expect(find.text('طلب سحب #902'), findsNothing);
    await tester.pumpAndSettle(); // shot 15
    await tapKey(tester, 'control-15-fig-19:2292'); await pick(tester, 'سامي علي'); await pick(tester, 'رفض • بيانات المحفظة غير صحيحة');
    await ready(tester, screen(48)); await tapKey(tester, 'control-48-fig-32:2890'); await ready(tester, screen(15));
    expect(jsonDecode(sent.single.body), {'decision': 'reject', 'reasonCode': 'wrong_account'});
    await settle(tester); await tapKey(tester, 'control-15-fig-19:2290'); await pick(tester, 'TX-5'); await ready(tester, screen(43));
    expect(find.text('متطابقة'), findsOneWidget); expect(find.text('GW-1024'), findsNothing);
    await tester.pumpAndSettle(); // shot 43
    await tapKey(tester, 'control-43-fig-32:2970'); await ready(tester, screen(48));
    await tapKey(tester, 'control-48-fig-32:2890'); await ready(tester, find.text('معتمدة'));
    await close(tester);
    await open(tester, home: 25);
    await tapKey(tester, 'control-25-fig-32:2864'); await pick(tester, 'جوالي (تجريبي)'); await ready(tester, screen(74));
    expect(find.text('تجريبي: لا أموال حقيقية'), findsOneWidget); expect(find.text('إنتاج'), findsNothing);
    await tester.pumpAndSettle(); // shot 74
    await tapKey(tester, 'control-74-fig-32:2962'); await ready(tester, find.byKey(const ValueKey('change-switch')));
    await tapKey(tester, 'change-switch'); await ready(tester, find.text('متوقفة'));
    expect(jsonDecode(sent.single.body), {'enabled': false, 'mode': 'sandbox'});
    await close(tester);
  });

  testWidgets('a press while the screen still loads says so and is answered when it can be', (tester) async {
    slow = Completer<void>(); addTearDown(() => slow = null);
    await open(tester, home: 15);
    await tapKey(tester, 'control-15-fig-19:2292');
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 700))); await tester.pumpAndSettle();
    expect(find.text('جارٍ التحميل، لحظة من فضلك'), findsOneWidget);
    expect(find.textContaining('سامي علي'), findsNothing);
    slow!.complete();
    await ready(tester, find.textContaining('سامي علي'));
    await settle(tester);
    expect(find.text('جارٍ التحميل، لحظة من فضلك'), findsNothing);
    expect(sent, isEmpty);
  });

  testWidgets('without the permission nothing opens and nothing is read', (tester) async {
    await open(tester, may: const ['fin-01.getFinancialDashboard']);
    await tapKey(tester, 'control-28-local-2-16-20-728');
    await ready(tester, screen(50)); expect(find.textContaining('هذا الإجراء خارج صلاحياتك'), findsOneWidget);
    await tapKey(tester, 'control-50-fig-32:2894'); await ready(tester, screen(28)); expect(screen(16), findsNothing);
    await close(tester);
  });
}
