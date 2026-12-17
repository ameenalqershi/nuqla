import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, actor, address, session, jsonResponse, tapKey;

const economy = '55555555-5555-4555-8555-555555555555', quoteId = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa';
const tripId = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb', captainId = 'cccccccc-cccc-4ccc-8ccc-cccccccccccc';
const pickup = Address(id: '88888888-8888-4888-8888-888888888888', label: 'انطلاق مؤكد', formattedAddress: 'عنوان الانطلاق', point: GeoPoint(latitude: 15.34, longitude: 44.21));
const method = PaymentMethod(id: '8434293b-ae71-4edc-b9fa-1b9348ae078e', kind: 'cash', label: 'نقداً', enabled: true);
Money yer(int minor) => Money(minorUnits: minor, currency: 'YER');
Finder screen(int n) => find.byKey(ValueKey('screen-$n'));

/// The answer of a sheet or a dialog arrives outside the test's own clock.
Future<void> settle(WidgetTester tester) async {
  for (var i = 0; i < 4; i++) {
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
    await tester.pumpAndSettle();
  }
}

void main() {
  late List<Map<String, dynamic>> booked;
  late List<String?> keys;
  late List<Promotion> offers;
  late List<Uri> opened;
  late bool refuse, openLinks;
  late int discount;

  Future<void> open(WidgetTester tester) async {
    booked = []; keys = []; opened = []; refuse = false; openLinks = true; discount = 20000;
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final now = DateTime.now().toUtc();
    offers = [Promotion(id: 'd0000000-2222-4222-8222-222222222222', code: 'NUQLA20', title: 'خصم 20%', discountBasisPoints: 2000, validFrom: now.subtract(const Duration(days: 1)),
        validTo: now.add(const Duration(days: 9)), enabled: true, version: 1, maximumDiscount: yer(50000), discountKind: 'percentage', eligibility: 'all')];
    final quote = FareQuote(id: quoteId, categoryId: economy, categoryName: 'اقتصادي', seats: 4, amount: yer(100000), distanceMeters: 1500, durationSeconds: 90,
        pickupEtaMinSeconds: 45, pickupEtaMaxSeconds: 60, available: true, expiresAt: now.add(const Duration(minutes: 5)), tariffVersion: 1);
    Trip trip(String status, int version) => Trip(id: tripId, referenceNumber: 'NU-C', riderId: actor, rider: const TripParty(id: actor, displayName: 'راكب'),
        paymentMethod: method, timeline: [TripStatusEvent(status: 'searching', occurredAt: now)], bookedAt: now, status: status, pickup: pickup, destination: address, quote: quote,
        paymentStatus: status == 'completed' ? 'succeeded' : 'pending', version: version, updatedAt: now, discount: yer(20000),
        captainId: status == 'completed' ? captainId : null, captain: status == 'completed' ? const TripParty(id: captainId, displayName: 'كابتن') : null,
        finalFare: status == 'completed' ? yer(110000) : null, completedAt: status == 'completed' ? now : null);
    final deps = AppDependencies(role: 'rider', enableCashCycle: true, enablePromotions: true, baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session(),
      openLink: (uri) async { opened.add(uri); return openLinks; },
      riderFareQualification: RiderFareQualification(economyCategoryId: economy, taxiCategoryId: '66666666-6666-4666-8666-666666666666',
          familyCategoryId: '77777777-7777-4777-8777-777777777777', confirmedPickup: (_) async => pickup),
      transport: MockClient((r) async {
        switch (r.url.path) {
          case '/api/v1/me/places': return jsonResponse({'items': []});
          case '/api/v1/locations/search': return jsonResponse(AddressPage(items: [address]).toJson());
          case '/api/v1/fare-quotes/options': return jsonResponse(FareOptions(quotes: [quote]).toJson());
          case '/api/v1/payment-methods': return jsonResponse(const PaymentMethodPage(items: [method]).toJson());
          case '/api/v1/promotions': return jsonResponse(PromotionPage(items: offers).toJson());
          case '/api/v1/referral': return jsonResponse(const Referral(code: 'AB12', shareUrl: 'https://api.test/invite/AB12').toJson());
          case '/api/v1/referral/redemptions':
            if ((jsonDecode(r.body) as Map)['code'] == 'FRIEND7') return jsonResponse(const Referral(code: 'AB12', shareUrl: 'https://api.test/invite/AB12').toJson());
            return http.Response(jsonEncode(const Problem(typeValue: 'https://nuqla.test/problems/missing', title: 'غير موجود', status: 404, code: 'resource_not_found', traceId: 't').toJson()), 404, headers: {'content-type': 'application/json; charset=utf-8'});
          case '/api/v1/coupons/check':
            final body = jsonDecode(r.body) as Map;
            if (body['code'] != 'NUQLA20') return jsonResponse(const CouponResult(eligible: false, reasonCode: 'coupon_not_found').toJson());
            return jsonResponse(CouponResult(eligible: true, discount: body['quoteId'] == null ? null : yer(discount)).toJson());
          case '/api/v1/trips':
            booked.add(jsonDecode(r.body) as Map<String, dynamic>); keys.add(r.headers['idempotency-key']);
            if (refuse) {
              return http.Response(jsonEncode(const Problem(typeValue: 'https://nuqla.test/problems/coupon', title: 'القسيمة لم تعد صالحة', status: 409, code: 'coupon_unavailable', traceId: 't').toJson()), 409, headers: {'content-type': 'application/problem+json; charset=utf-8'});
            }
            return jsonResponse(trip('searching', 1).toJson());
          case '/api/v1/trips/$tripId': return jsonResponse(trip('completed', 2).toJson());
          case '/api/v1/trips/$tripId/receipt':
            return jsonResponse(TripReceipt(tripId: tripId, receiptNumber: 'R-1', fare: yer(110000), waitingFee: yer(0), tip: yer(0), discount: yer(20000), paid: yer(90000),
                paymentMethod: method, issuedAt: now).toJson());
          default: throw StateError('Unexpected ${r.method} ${r.url.path}');
        }
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'rider', screens: nuqlaScreens, start: 1, home: 2, dependencies: deps));
    await tester.pumpAndSettle();
  }

  /// Home, menu, offers: the rider's own way to the coupon.
  Future<void> toOffers(WidgetTester tester) async {
    await tapKey(tester, 'rider-02-fig-19:1980');
    await tapKey(tester, 'rider-31-fig-19:1994');
    expect(screen(27), findsOneWidget);
  }
  Future<void> backHome(WidgetTester tester) async {
    tester.state<NavigatorState>(find.byType(Navigator).last).popUntil((r) => r.isFirst);
    await tester.pumpAndSettle();
  }
  Future<void> toFare(WidgetTester tester) async {
    await tapKey(tester, 'rider-02-fig-19:1982');
    await tester.enterText(find.byKey(const ValueKey('design-field-query')), 'صنعاء');
    await tapKey(tester, 'design-search-submit');
    await tapKey(tester, 'rider-29-fig-19:2046');
    expect(screen(4), findsOneWidget);
  }
  Future<void> confirmCash(WidgetTester tester) async {
    await tapKey(tester, 'rider-04-fig-19:2058');
    await tapKey(tester, 'rider-22-local-4-None-20-754');
  }

  testWidgets('a typed code lowers the fare that is booked, and the receipt shows what was paid', (tester) async {
    await open(tester);
    await toOffers(tester);
    expect(find.text('الخصومات المتاحة: 1'), findsOneWidget);
    await tapKey(tester, 'rider-27-fig-19:2104');
    await tester.enterText(find.byKey(const ValueKey('design-field-promo-code')), 'wrong');
    await tapKey(tester, 'rider-19-fig-19:2110');
    expect(find.text('رمز الخصم غير صحيح'), findsOneWidget);
    expect(screen(19), findsOneWidget);
    await tester.enterText(find.byKey(const ValueKey('design-field-promo-code')), ' nuqla20 ');
    await tapKey(tester, 'rider-19-fig-19:2110');
    expect(screen(27), findsOneWidget);
    expect(find.textContaining('مُطبّق على رحلتك القادمة'), findsOneWidget);
    await backHome(tester);
    await toFare(tester);
    expect(find.text('YER 800'), findsOneWidget);
    expect(find.textContaining('بعد خصم 200'), findsOneWidget);
    await confirmCash(tester);
    await tapKey(tester, 'rider-04-fig-19:2058');
    expect(screen(32), findsOneWidget);
    expect(booked.single['couponCode'], 'NUQLA20');
    expect(booked.single['couponDiscount'], yer(20000).toJson());
    await tapKey(tester, 'rider-32-fig-19:2080'); await settle(tester);
    expect(screen(9), findsOneWidget);
    expect(find.text('900.00 ر.ي'), findsOneWidget);
    await tapKey(tester, nuqlaScreens[9]!.actions.firstWhere((a) => a.target == 56).id); await settle(tester);
    expect(screen(56), findsOneWidget);
    expect(find.text('1100.00 ر.ي'), findsOneWidget);
    expect(find.text('200.00 ر.ي'), findsOneWidget);
    expect(find.text('900.00 ر.ي'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('a refused discount books nothing, returns to the full fare and needs a new confirmation', (tester) async {
    await open(tester);
    await toOffers(tester);
    await tapKey(tester, 'rider-27-fig-19:2102');
    await tester.tap(find.textContaining('بحد أقصى 500 ر.ي')); await settle(tester);
    expect(find.textContaining('مُطبّق على رحلتك القادمة'), findsOneWidget);
    await backHome(tester);
    await toFare(tester);
    await confirmCash(tester);
    refuse = true;
    await tapKey(tester, 'rider-04-fig-19:2058');
    expect(screen(4), findsOneWidget);
    expect(find.text('YER 1000'), findsOneWidget);
    refuse = false;
    await tapKey(tester, 'rider-04-fig-19:2058');
    expect(booked, hasLength(2));
    expect(booked.last.containsKey('couponCode'), isFalse);
    expect(keys.toSet(), hasLength(2));
  });

  testWidgets('an empty list keeps the original empty screen, and an empty code removes the applied one', (tester) async {
    await open(tester);
    offers = [];
    await toOffers(tester);
    expect(find.text('لا توجد خصومات حاليًا'), findsOneWidget);
    await tapKey(tester, 'rider-27-fig-19:2102');
    expect(screen(40), findsOneWidget);
    await tapKey(tester, 'rider-40-fig-19:2108');
    await tester.enterText(find.byKey(const ValueKey('design-field-promo-code')), 'NUQLA20');
    await tapKey(tester, 'rider-19-fig-19:2110');
    expect(screen(27), findsOneWidget);
    await tapKey(tester, 'rider-27-fig-19:2104');
    expect(tester.widget<TextField>(find.byKey(const ValueKey('design-field-promo-code'))).controller!.text, 'NUQLA20');
    await tester.enterText(find.byKey(const ValueKey('design-field-promo-code')), '');
    await tapKey(tester, 'rider-19-fig-19:2110');
    expect(find.text('استخدم رمزًا ترويجيًا'), findsOneWidget);
  });

  testWidgets('the code of a friend is recorded as an invitation, and an unknown code is refused', (tester) async {
    await open(tester);
    await toOffers(tester);
    await tapKey(tester, 'rider-27-fig-19:2104');
    for (final (typed, answer) in const [('WRONG9', 'رمز الخصم غير صحيح'), ('FRIEND7', 'سُجّلت دعوة صديقك')]) {
      await tester.enterText(find.byKey(const ValueKey('design-field-promo-code')), typed);
      await tapKey(tester, 'rider-19-fig-19:2110');
      expect(find.text(answer), findsOneWidget);
      ScaffoldMessenger.of(tester.element(screen(19))).clearSnackBars(); await tester.pumpAndSettle();
    }
    expect(tester.takeException(), isNull);
  });

  testWidgets('the invitation is shared or copied with the real link', (tester) async {
    String? copied;
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, (call) async {
      if (call.method == 'Clipboard.setData') copied = (call.arguments as Map)['text'] as String;
      return null;
    });
    addTearDown(() => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, null));
    await open(tester);
    await toOffers(tester);
    await tapKey(tester, 'rider-27-fig-19:2106');
    expect(find.textContaining('AB12'), findsOneWidget);
    final share = nuqlaScreens[28]!.actions.firstWhere((a) => a.notice != null).id;
    await tapKey(tester, share);
    await tester.tap(find.text('واتساب')); await settle(tester);
    expect(opened.single.host, 'wa.me');
    expect(opened.single.queryParameters['text'], contains('https://api.test/invite/AB12'));
    expect(copied, isNull);
    openLinks = false;
    await tapKey(tester, share);
    await tester.tap(find.text('واتساب')); await settle(tester);
    expect(copied, 'https://api.test/invite/AB12');
  });
}
