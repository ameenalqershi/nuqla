import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, session, jsonResponse, tapKey;

Money yer(int rials) => Money(minorUnits: rials * 100, currency: 'YER');
String id(int n) => '${n}0000000-2222-4222-8222-222222222222';
Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
Finder input(String key) => find.byKey(ValueKey('design-field-$key'));
Future<void> until(WidgetTester tester, Finder finder) async {
  for (var i = 0; i < 100 && finder.evaluate().isEmpty; i++) {
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
    await tester.pump(const Duration(milliseconds: 20));
  }
  await tester.pumpAndSettle();
  expect(finder, findsWidgets);
}

void main() {
  testWidgets('original 26 asks for a withdrawal and 51 opens each result on its own screen', (tester) async {
    final sent = <http.Request>[];
    var lost = 0;
    final rows = <Withdrawal>[for (final (i, s) in const ['succeeded', 'rejected', 'processing', 'failed'].indexed)
      Withdrawal(id: id(i + 1), amount: yer(1000 * (i + 1)), status: s, version: 2, referenceNumber: 'W-${i + 1}', providerName: 'جوالي (تجريبي)', maskedAccount: '•••• 567',
          reasonCode: s == 'rejected' ? 'wrong_account' : s == 'failed' ? 'account_rejected' : null)];
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'captain', enablePayments: true, baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session(),
      transport: MockClient((r) async {
        final path = r.url.path.substring('/api/v1/'.length);
        if (r.method == 'POST') {
          sent.add(r);
          if (lost > 0) { lost--; throw http.ClientException('lost'); }
          final body = jsonDecode(r.body) as Map<String, dynamic>;
          if (path == 'payout-methods') return jsonResponse(PayoutMethod(id: id(8), providerId: body['providerId'] as String, label: 'جيب (تجريبي)', maskedAccount: '•••• 567', active: true).toJson());
          expect(path, 'withdrawals');
          final w = Withdrawal(id: id(9), amount: Money.fromJson(body['amount'] as Map<String, dynamic>), status: 'pending', version: 1, referenceNumber: 'W-9');
          rows.insert(0, w);
          return jsonResponse(w.toJson());
        }
        if (path == 'wallet') return jsonResponse(Wallet(id: session().actorId, available: yer(42500), held: yer(0), version: 1, updatedAt: DateTime.now().toUtc(), mode: 'sandbox').toJson());
        if (path == 'payment-providers/available') return jsonResponse(RiderPaymentProviderPage(items: [RiderPaymentProvider(id: id(5), name: 'جوالي (تجريبي)', enabled: true), RiderPaymentProvider(id: id(6), name: 'جيب (تجريبي)', enabled: true)]).toJson());
        if (path == 'payout-methods') return jsonResponse(const PayoutMethodPage(items: []).toJson());
        if (path == 'withdrawals') return jsonResponse(WithdrawalPage(items: rows).toJson());
        if (path.startsWith('withdrawals/')) return jsonResponse(rows.firstWhere((w) => path.endsWith(w.id)).toJson());
        return http.Response('{}', 404);
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 20, home: 9, dependencies: deps));
    await until(tester, find.text('تجريبي • محجوز: 0.00 ر.ي'));
    await tapKey(tester, 'captain-09-fig-19:2156');
    await until(tester, find.text('جوالي (تجريبي)'));
    await tester.enterText(input('epay-out-amount'), '50000');
    await tapKey(tester, 'captain-26-fig-32:2718');
    await until(tester, find.text('المتاح للسحب 42500.00 ر.ي'));
    await tester.enterText(input('epay-out-amount'), '10000');
    await tapKey(tester, 'captain-26-fig-32:2718');
    await until(tester, find.text('اكتب رقم محفظتك الإلكترونية'));
    await tester.enterText(input('epay-out-phone'), '771234567');
    await tapKey(tester, 'epay-out-wallet'); await until(tester, find.text('جيب (تجريبي)'));
    await tester.tap(find.text('جيب (تجريبي)')); await tester.pumpAndSettle();
    ScaffoldMessenger.of(tester.element(screen(26))).clearSnackBars();
    await tester.pumpAndSettle(); // shot 26
    await tapKey(tester, 'captain-26-fig-32:2718');
    await until(tester, find.byKey(const ValueKey('change-send'))); expect(sent, isEmpty);
    lost = 1;
    await tapKey(tester, 'change-send'); expect(screen(26), findsOneWidget);
    await tapKey(tester, 'captain-26-fig-32:2718'); await until(tester, find.byKey(const ValueKey('change-send')));
    await tapKey(tester, 'change-send'); await until(tester, screen(39));
    expect(sent.map((r) => r.url.path.split('/').last), ['payout-methods', 'payout-methods', 'withdrawals']);
    expect(sent[0].headers['idempotency-key'], sent[1].headers['idempotency-key']);
    expect(jsonDecode(sent[1].body), {'providerId': id(6), 'accountPhone': '+967771234567'});
    expect(jsonDecode(sent[2].body), {'amount': yer(10000).toJson(), 'payoutMethodId': id(8)});
    expect(find.text('10000.00 ر.ي • قيد المراجعة'), findsOneWidget);
    await tester.pumpAndSettle(); // shot 39
    await tapKey(tester, 'captain-39-fig-32:2734'); await until(tester, find.text('ناجحة • 1000.00 ر.ي'));
    expect(find.text('#W-1048'), findsNothing);
    await tester.pumpAndSettle(); // shot 51
    await tapKey(tester, 'captain-51-fig-32:2770'); await until(tester, screen(40));
    await tapKey(tester, 'captain-40-fig-32:2738'); await until(tester, screen(9));
    await tapKey(tester, 'captain-09-fig-32:2708'); await until(tester, find.text('مرفوضة • 2000.00 ر.ي'));
    await tapKey(tester, 'captain-51-fig-32:2772'); await until(tester, screen(41));
    expect(find.textContaining('رقم المحفظة غير صحيح'), findsOneWidget);
    await tester.pumpAndSettle(); // shot 41
    await tapKey(tester, 'captain-41-fig-32:2740'); await until(tester, screen(26));
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 26 corrects the number of a saved wallet', (tester) async {
    final sent = <http.Request>[];
    var account = PayoutMethod(id: id(8), providerId: id(5), label: 'جوالي (تجريبي)', maskedAccount: '•••• 567', active: true, version: 3);
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'captain', enablePayments: true, baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session(),
      transport: MockClient((r) async {
        final path = r.url.path.substring('/api/v1/'.length);
        if (r.method == 'PUT') {
          sent.add(r); expect(path, 'payout-methods/${id(8)}');
          account = PayoutMethod(id: id(8), providerId: id(5), label: 'جوالي (تجريبي)', maskedAccount: '•••• 568', active: true, version: 4);
          return jsonResponse(account.toJson());
        }
        if (path == 'wallet') return jsonResponse(Wallet(id: session().actorId, available: yer(42500), held: yer(0), version: 1, updatedAt: DateTime.now().toUtc(), mode: 'sandbox').toJson());
        if (path == 'payment-providers/available') return jsonResponse(RiderPaymentProviderPage(items: [RiderPaymentProvider(id: id(5), name: 'جوالي (تجريبي)', enabled: true)]).toJson());
        if (path == 'payout-methods') return jsonResponse(PayoutMethodPage(items: [account]).toJson());
        return http.Response('{}', 404);
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 20, home: 9, dependencies: deps));
    await until(tester, find.text('تجريبي • محجوز: 0.00 ر.ي'));
    await tapKey(tester, 'captain-09-fig-19:2156'); await until(tester, find.textContaining('•••• 567'));
    await tapKey(tester, 'epay-out-wallet'); await until(tester, find.text('تعديل رقم جوالي (تجريبي)'));
    await tester.tap(find.text('تعديل رقم جوالي (تجريبي)')); await until(tester, find.byKey(const ValueKey('change-value')));
    await tester.enterText(find.byKey(const ValueKey('change-value')), '771234568');
    await tester.tap(find.byKey(const ValueKey('change-next'))); await until(tester, find.text('عُدّل رقم المحفظة'));
    expect(sent.single.headers['if-match'], '"3"');
    expect(jsonDecode(sent.single.body), {'providerId': id(5), 'accountPhone': '+967771234568'});
    expect(find.textContaining('•••• 568'), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });
}
