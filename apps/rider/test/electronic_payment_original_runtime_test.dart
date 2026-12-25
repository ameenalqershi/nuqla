import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, session, jsonResponse, tapKey;
import 'cancellation_receipt_original_runtime_test.dart' show CashFixture, tripId;
import 'trip_recovery_original_runtime_test.dart' show MemoryJournal, MemoryCancellationJournal, untilScreen;

const payId = '77777777-7777-4777-8777-777777777777', walletId = '5b1f3c52-0d6e-4c1b-9a53-1d8f5a0c00ff';
String gate(int n) => '5b1f3c52-0d6e-4c1b-9a53-1d8f5a0c000$n';
Money yer(num rials) => Money(minorUnits: (rials * 100).round(), currency: 'YER');
Finder input(String key) => find.byKey(ValueKey('design-field-$key'));

void main() {
  late CashFixture f;
  late List<http.Request> sent;
  late String status, kind;
  late int lost, balance;
  late bool paid;
  late Money tip;
  String? payProvider, failure;

  Trip trip() => Trip.fromJson(f.trip('completed', 5).toJson()
    ..['paymentStatus'] = paid ? 'succeeded' : 'pending'
    ..addAll(paid ? {'paymentMethod': PaymentMethod(id: payProvider!, kind: payProvider == walletId ? 'wallet' : 'provider', label: payProvider == walletId ? 'محفظة نقلة (تجريبية)' : 'جيب (تجريبي)', enabled: true).toJson()} : {}));
  PaymentIntent payment(Money amount) => PaymentIntent(id: payId, reference: 'TX-77777777', amount: amount, status: status, failureCode: failure, updatedAt: f.now, version: 1,
      fee: yer(0), total: amount, providerName: 'جيب (تجريبي)', kind: kind, tripId: kind == 'topUp' ? null : tripId);

  Future<void> open(WidgetTester tester) async {
    f = CashFixture(); sent = []; status = 'pending'; kind = 'topUp'; lost = 0; balance = 25000; paid = false; tip = yer(0); payProvider = null; failure = null;
    var amount = yer(0);
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'rider', enablePayments: true, paymentPollInterval: const Duration(milliseconds: 300), enableCashCycle: true, enableTripRecovery: true, enableTripHistory: true,
      bookingJournal: MemoryJournal(), cancellationJournal: MemoryCancellationJournal(), baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session(),
      transport: MockClient((r) async {
        final path = r.url.path.substring('/api/v1/'.length), later = DateTime.now().toUtc().add(const Duration(minutes: 5));
        if (r.method != 'GET') {
          sent.add(r);
          if (lost > 0) { lost--; throw http.ClientException('lost'); }
          final body = r.body.isEmpty ? const {} : jsonDecode(r.body) as Map<String, dynamic>;
          if (body['amount'] case final Map<String, dynamic> m) amount = Money.fromJson(m);
          switch (path) {
            case 'wallet/top-up-quotes': return jsonResponse(TopUpQuote(id: payId, amount: amount, fee: yer(0), total: amount, expiresAt: later).toJson());
            case 'wallet/top-ups': return jsonResponse(payment(amount).toJson());
            case 'wallet/transfer-quotes': return jsonResponse(TransferQuote(id: payId, recipientDisplayName: 'سالم ح.', maskedRecipient: '+967 77• ••• 567', amount: amount, fee: yer(0), total: amount, expiresAt: later).toJson());
            case 'wallet/transfers': return jsonResponse(TransferReceipt(id: payId, amount: amount, status: 'completed', createdAt: f.now).toJson());
            case 'payments':
              kind = 'fare'; payProvider = body['paymentMethodId'] as String;
              if (payProvider == walletId) { status = 'succeeded'; paid = true; }
              return jsonResponse(payment(amount).toJson());
            case 'tips': tip = amount; return jsonResponse((payment(amount).toJson()..['kind'] = 'tip')..['status'] = 'succeeded');
            case 'me/preferences': return jsonResponse(body);
          }
          throw StateError('Unexpected $path');
        }
        switch (path) {
          case 'me/places': return jsonResponse({'items': []});
          case 'wallet': return jsonResponse(Wallet(id: session().actorId, available: yer(balance), held: yer(0), version: 1, updatedAt: f.now, mode: 'sandbox').toJson());
          case 'payment-methods': return jsonResponse(PaymentMethodPage(items: [f.trip('completed', 5).paymentMethod, PaymentMethod(id: walletId, kind: 'wallet', label: 'محفظة نقلة (تجريبية)', enabled: true)]).toJson());
          case 'payment-providers/available': return jsonResponse(RiderPaymentProviderPage(items: [for (var i = 1; i < 4; i++) RiderPaymentProvider(id: gate(i), name: '${const ['جوالي', 'جيب', 'كاش'][i - 1]} (تجريبي)', enabled: i != 3)]).toJson());
          case 'payments/$payId': return jsonResponse(payment(amount).toJson());
          case 'payments/$payId/receipt': return jsonResponse(PaymentReceipt(paymentId: payId, reference: 'TX-77777777', amount: amount, fee: yer(0), total: amount, providerName: 'جيب (تجريبي)', status: 'succeeded', occurredAt: DateTime.utc(2026, 12, 17, 9, 5)).toJson());
          case 'me/preferences': return jsonResponse(const Preferences(language: 'ar', pushEnabled: true, marketingEnabled: false, autoTipBasisPoints: 500).toJson());
          case 'trips': return jsonResponse(TripPage(items: [if (!r.url.queryParameters.containsKey('status')) trip()]).toJson());
          case 'trips/$tripId': return jsonResponse(trip().toJson());
          case 'trips/$tripId/receipt':
            final t = trip();
            return jsonResponse(TripReceipt(tripId: tripId, receiptNumber: 'NU-1', fare: t.finalFare!, waitingFee: yer(0), tip: tip, discount: yer(0),
                paid: Money(minorUnits: t.finalFare!.minorUnits + tip.minorUnits, currency: 'YER'), paymentMethod: t.paymentMethod, issuedAt: f.now).toJson());
        }
        throw StateError('Unexpected $path');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'rider', screens: nuqlaScreens, start: 1, home: 2, dependencies: deps));
    await untilScreen(tester, 2);
    await tapKey(tester, 'rider-02-fig-19:1980');
  }
  Future<void> until(WidgetTester tester, Finder finder) async {
    for (var i = 0; i < 100 && finder.evaluate().isEmpty; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
      await tester.pump(const Duration(milliseconds: 20));
    }
    await tester.pumpAndSettle();
    expect(finder, findsWidgets);
  }
  Future<void> close(WidgetTester tester) async {
    ScaffoldMessenger.of(tester.element(find.byType(Scaffold).first)).clearSnackBars();
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  }
  Map<String, dynamic> body(http.Request r) => jsonDecode(r.body) as Map<String, dynamic>;

  testWidgets('a trial top-up is reviewed, charged once and shown only after the provider answers', (tester) async {
    await open(tester);
    await tapKey(tester, 'rider-31-fig-19:1992');
    await until(tester, find.text('تجريبي • محجوز: 0 ر.ي'));
    await tapKey(tester, 'rider-07-fig-19:2014');
    await until(tester, find.text('جوالي (تجريبي)'));
    await tapKey(tester, 'rider-17-fig-19:2024');
    await until(tester, find.text('اكتب المبلغ'));
    expect(sent, isEmpty);
    await tester.enterText(input('epay-top-amount'), '٥٠٠٠');
    await tester.pumpAndSettle(); // shot 17
    await tapKey(tester, 'rider-17-fig-19:2024');
    await until(tester, find.byKey(const ValueKey('screen-18')));
    expect(find.text('5,000 ر.ي'), findsNWidgets(2)); expect(find.text('YER 5,000'), findsNothing);
    await tester.pumpAndSettle(); // shot 18
    await tapKey(tester, 'rider-18-fig-19:2026');
    await until(tester, find.byKey(const ValueKey('screen-23')));
    expect(find.byKey(const ValueKey('rider-23-local-5-None-20-358')), findsNothing);
    await tapKey(tester, 'rider-23-local-4-None-20-282');
    await until(tester, find.text('هذه الوسيلة متوقفة مؤقتًا'));
    await tapKey(tester, 'rider-23-local-3-None-20-206');
    await tester.pumpAndSettle(); // shot 23
    lost = 0;
    // Another gateway is priced again before the charge.
    await tapKey(tester, 'rider-23-fig-32:2626');
    await until(tester, find.byKey(const ValueKey('screen-45')));
    expect(sent.map((r) => r.url.path.split('/').last), ['top-up-quotes', 'top-up-quotes', 'top-ups']);
    expect(body(sent[1])['paymentMethodId'], gate(2));
    expect(find.text('المرجع: TX-77777777'), findsOneWidget);
    await tester.pumpAndSettle(); // shot 45
    status = 'succeeded'; balance = 30000;
    for (var i = 0; i < 30 && find.byKey(const ValueKey('screen-44')).evaluate().isEmpty; i++) {
      await tester.pump(const Duration(milliseconds: 100));
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
    }
    await until(tester, find.byKey(const ValueKey('screen-44')));
    expect(find.text('5,000 ر.ي'), findsOneWidget);
    await tester.pumpAndSettle(); // shot 44
    await tapKey(tester, 'rider-44-fig-32:2576');
    await until(tester, find.text('17 ديسمبر • 12:05'));
    expect(find.text('جيب (تجريبي)'), findsOneWidget); expect(find.text('TX-1048'), findsNothing);
    await tester.pumpAndSettle(); // shot 60
    await tapKey(tester, 'rider-60-fig-32:2612');
    await until(tester, find.text('30,000 ر.ي'));
    await close(tester);
  });

  testWidgets('a refused payment says why and a lost reply repeats the same command', (tester) async {
    await open(tester);
    await tapKey(tester, 'rider-31-fig-19:1992'); await until(tester, find.textContaining('تجريبي'));
    await tapKey(tester, 'rider-07-fig-19:2014'); await until(tester, find.text('جوالي (تجريبي)'));
    await tester.enterText(input('epay-top-amount'), '1013');
    await tapKey(tester, 'rider-17-fig-19:2024'); await until(tester, find.byKey(const ValueKey('screen-18')));
    await tapKey(tester, 'rider-18-fig-19:2026'); await until(tester, find.byKey(const ValueKey('screen-23')));
    lost = 1;
    await tapKey(tester, 'rider-23-fig-32:2626');
    expect(find.byKey(const ValueKey('screen-23')), findsOneWidget);
    status = 'failed'; failure = 'insufficient_funds';
    await tapKey(tester, 'rider-23-fig-32:2626');
    await until(tester, find.byKey(const ValueKey('screen-43')));
    expect(sent[1].headers['idempotency-key'], sent[2].headers['idempotency-key']);
    expect(find.textContaining('لا يكفي'), findsOneWidget);
    await tester.pumpAndSettle(); // shot 43
    await close(tester);
  });

  testWidgets('a transfer is confirmed against the hinted name and the tip share is saved', (tester) async {
    await open(tester);
    await tapKey(tester, 'rider-31-fig-19:1992'); await until(tester, find.textContaining('تجريبي'));
    await tapKey(tester, 'rider-07-fig-32:2550'); await until(tester, input('epay-send-phone'));
    await tester.enterText(input('epay-send-phone'), '123');
    await tapKey(tester, 'rider-53-fig-32:2556'); await until(tester, find.text('اكتب رقم هاتف يمني صحيحًا'));
    await tester.enterText(input('epay-send-phone'), '771234567'); await tester.enterText(input('epay-send-amount'), '500');
    await tester.pumpAndSettle(); // shot 53
    await tapKey(tester, 'rider-53-fig-32:2556'); await until(tester, find.textContaining('سالم ح.'));
    expect(body(sent.single)['recipientPhone'], '+967771234567');
    await tester.pumpAndSettle(); // shot 55
    await tapKey(tester, 'rider-55-local-1-7-20-754'); await until(tester, find.text('تم التحويل'));
    expect(find.byKey(const ValueKey('screen-7')), findsOneWidget);
    await tapKey(tester, 'rider-07-fig-32:2552'); await until(tester, find.text('محددة'));
    // The saved share is sent only when another one was chosen.
    final before = sent.length;
    await tapKey(tester, 'rider-25-fig-32:2554'); await until(tester, find.text('لم تتغير أي قيمة'));
    expect(sent, hasLength(before)); expect(find.byKey(const ValueKey('screen-25')), findsOneWidget);
    await tapKey(tester, 'rider-25-local-4-None-20-267');
    await tester.pumpAndSettle(); // shot 25
    await tapKey(tester, 'rider-25-fig-32:2554'); await until(tester, find.byKey(const ValueKey('screen-7')));
    expect(body(sent.last), containsPair('autoTipBasisPoints', 1000)); expect(body(sent.last), containsPair('pushEnabled', true));
    await close(tester);
  });

  testWidgets('a finished trip is paid from the wallet, then tipped once', (tester) async {
    await open(tester);
    await tapKey(tester, 'rider-31-fig-19:1990'); await untilScreen(tester, 26); await until(tester, find.textContaining('مكتملة'));
    await tapKey(tester, 'rider-26-fig-19:2096'); await untilScreen(tester, 9);
    await tapKey(tester, 'rider-09-fig-32:2558'); await untilScreen(tester, 22);
    await until(tester, find.textContaining('25,000 ر.ي'));
    await tapKey(tester, 'rider-22-local-3-None-20-191');
    expect(find.text('25,000 ر.ي • تجريبي • محددة'), findsOneWidget);
    await tester.pumpAndSettle(); // shot 22
    await tapKey(tester, 'rider-22-local-4-None-20-754');
    await until(tester, find.byKey(const ValueKey('change-pay'))); expect(sent, isEmpty);
    await tapKey(tester, 'change-pay');
    await untilScreen(tester, 44);
    expect(body(sent.single), {'tripId': tripId, 'paymentMethodId': walletId, 'amount': trip().finalFare!.toJson()});
    expect(find.textContaining('دُفعت أجرة رحلتك'), findsOneWidget);
    await tapKey(tester, 'rider-44-fig-32:2574'); await untilScreen(tester, 7);
    await tapKey(tester, 'rider-07-fig-19:2435'); await untilScreen(tester, 9);
    await tapKey(tester, 'rider-09-fig-32:2558'); await untilScreen(tester, 56);
    await tapKey(tester, 'epay-tip'); await until(tester, find.text('10% • 133 ر.ي'));
    await tester.tap(find.text('10% • 133 ر.ي'));
    await until(tester, find.textContaining('وصلت إكراميتك'));
    expect(body(sent.last)['amount'], yer(133).toJson());
    await until(tester, find.text('133 ر.ي'));
    expect(find.byKey(const ValueKey('epay-tip')), findsNothing);
    ScaffoldMessenger.of(tester.element(find.byType(Scaffold).first)).clearSnackBars();
    await tester.pumpAndSettle(); // shot 56
    await close(tester);
  });
}
