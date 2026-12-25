import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'cancellation_receipt_original_runtime_test.dart'
    show CashFixture, captainId, economy, family, method, pickup, taxi, tripId;
import 'device_pickup_original_runtime_test.dart' show FakePickup, policy;
import 'original_runtime_test.dart' show MemoryVault, actor, address, jsonResponse, placeId, session, tapKey;
import 'support_original_runtime_test.dart' show SupportServer;
import 'trip_recovery_original_runtime_test.dart' show MemoryCancellationJournal, MemoryJournal;

/// Presses and states that used to say nothing, or something unclear, in the rider app.
typedef Answer = http.Response Function(http.Request request);

http.Response _problem(int status, String title, String code) => http.Response.bytes(
  utf8.encode(jsonEncode({'type': 'about:blank', 'title': title, 'status': status, 'code': code})),
  status,
  headers: {'content-type': 'application/problem+json; charset=utf-8'},
);

Finder _screen(int n) => find.byKey(ValueKey('screen-$n'));

Future<void> _until(WidgetTester tester, Finder finder) async {
  for (var i = 0; i < 100 && finder.evaluate().isEmpty; i++) {
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
    await tester.pump(const Duration(milliseconds: 20));
  }
  expect(finder, findsWidgets);
}

final class _App {
  _App(this.tester);
  final WidgetTester tester;
  final answers = <String, Answer>{};
  final sent = <String>[];
  FakePickup? gps;

  Future<void> open(int home) async {
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(
      role: 'rider',
      enableCashCycle: true,
      enableTripRecovery: true,
      enableTripHistory: true,
      bookingJournal: MemoryJournal(),
      cancellationJournal: MemoryCancellationJournal(),
      enableTripRatings: true,
      enableSupport: true,
      enablePromotions: true,
      documentImages: ({required bool camera}) async => Uint8List(0),
      baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = session(),
      riderLocationSource: gps,
      riderPickupPolicy: gps == null ? null : policy,
      riderFareQualification: RiderFareQualification(
        economyCategoryId: economy,
        taxiCategoryId: taxi,
        familyCategoryId: family,
        confirmedPickup: (_) async => pickup,
        cancellationReasons: const {'changed': 'تغيرت خطتي'},
      ),
      transport: MockClient((r) async {
        final name = '${r.method} ${r.url.path.substring('/api/v1/'.length)}';
        sent.add(name);
        // The start of the app looks for a trip that still runs.
        final looks = r.url.queryParameters.containsKey('status'), answer = answers[name];
        if (answer != null && !looks) return answer(r);
        return switch (name) {
          'GET me/places' => jsonResponse({'items': []}),
          'GET payment-methods' => jsonResponse(const PaymentMethodPage(items: [method]).toJson()),
          'GET trips' => jsonResponse(const TripPage(items: []).toJson()),
          'GET promotions' => jsonResponse({'items': []}),
          _ => _problem(404, 'المورد غير موجود', 'not_found'),
        };
      }),
    );
    addTearDown(deps.dispose);
    await tester.pumpWidget(
      NuqlaRuntimeApp(role: 'rider', screens: nuqlaScreens, start: 1, home: home, dependencies: deps),
    );
    await _until(tester, _screen(home));
    await _settle();
  }

  /// The reads of a screen end.
  Future<void> _settle() async {
    for (var i = 0; i < 8; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
      await tester.pump(const Duration(milliseconds: 20));
    }
    await tester.pumpAndSettle();
  }

  Future<void> press(String id) async {
    await tapKey(tester, id);
    await _settle();
  }

  /// A drawn button that is not a live one at this moment.
  Future<void> pressDrawn(int screen, double x, double y) async {
    await tester.tapAt(Offset(x, y));
    await _settle();
  }

  Future<void> says(String text) => _until(tester, find.text(text));

  Future<void> close() async {
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  }
}

void main() {
  testWidgets('the search shows the pickup point that was just confirmed', (tester) async {
    final app = _App(tester)..gps = (FakePickup()..allowed = true);
    app.answers['POST locations/reverse'] = (_) => jsonResponse(pickup.toJson());
    await app.open(2);
    await app.press('rider-02-fig-19:1982');
    expect(_screen(3), findsOneWidget);
    expect(find.text('اختر نقطة انطلاقك على الخريطة'), findsOneWidget);
    final here = nuqlaScreens[3]!.actions.firstWhere((a) => a.target == 20).id;
    await app.press(here);
    expect(_screen(20), findsOneWidget);
    await app.press('rider-20-fig-19:2038');
    expect(_screen(3), findsOneWidget);
    expect(find.text('انطلاق مؤكد'), findsOneWidget);
    expect(find.text('اختر نقطة انطلاقك على الخريطة'), findsNothing);
    await app.close();
  });

  testWidgets('prices that fail after the pickup was confirmed leave the map ready to confirm again', (tester) async {
    final app = _App(tester)..gps = (FakePickup()..allowed = true);
    final f = CashFixture();
    var fail = true;
    app.answers.addAll({
      'POST locations/reverse': (_) => jsonResponse(pickup.toJson()),
      'POST locations/search': (_) => jsonResponse(AddressPage(items: [address]).toJson()),
      'POST fare-quotes/options': (_) => fail
          ? _problem(503, 'الخدمة متوقفة مؤقتًا', 'unavailable')
          : jsonResponse(FareOptions(quotes: [f.quote]).toJson()),
    });
    await app.open(3);
    await tester.enterText(find.byKey(const ValueKey('design-field-query')), 'صنعاء');
    await app.press('design-search-submit');
    await app.press('rider-29-fig-19:2046');
    expect(_screen(20), findsOneWidget);
    await app.press('rider-20-fig-19:2038');
    expect(_screen(20), findsOneWidget);
    expect(find.text('أعد تحديد نقطة الانطلاق'), findsNothing);
    expect(find.text('تأكيد الموقع'), findsOneWidget);
    expect(find.text('انطلاق مؤكد'), findsWidgets);
    fail = false;
    await app.press('rider-20-fig-19:2038');
    expect(_screen(4), findsOneWidget);
    await app.close();
  });

  testWidgets('a category without an offer says so, and prices that ended are read again', (tester) async {
    final app = _App(tester);
    var asked = 0;
    app.answers.addAll({
      'POST locations/search': (_) => jsonResponse(AddressPage(items: [address]).toJson()),
      'POST fare-quotes/options': (_) {
        final first = asked++ == 0, base = CashFixture().quote.toJson();
        base['expiresAt'] = DateTime.now().toUtc().add(Duration(seconds: first ? 2 : 300)).toIso8601String();
        return jsonResponse({'quotes': [base]});
      },
    });
    await app.open(3);
    await tester.enterText(find.byKey(const ValueKey('design-field-query')), 'صنعاء');
    await app.press('design-search-submit');
    await app.press('rider-29-fig-19:2046');
    expect(_screen(4), findsOneWidget);
    String to(int target) => nuqlaScreens[4]!.actions.firstWhere((a) => a.target == target).id;
    await app.press(to(5));
    expect(find.text('هذه الفئة غير متاحة لرحلتك الآن'), findsOneWidget);
    await tester.runAsync(() => Future<void>.delayed(const Duration(seconds: 2)));
    await tester.pump(const Duration(seconds: 2));
    expect(asked, 1);
    await app.press(to(32));
    expect(asked, 2);
    expect(_screen(4), findsOneWidget);
    expect(find.text('4.90 ر.ي'), findsOneWidget);
    await app.close();
  });

  testWidgets('saved places: only a place is a button, an unchanged one is not sent, and deleting is explained', (
    tester,
  ) async {
    final app = _App(tester);
    final place = SavedPlace(id: placeId, kind: 'work', label: 'المكتب', address: address, version: 1);
    app.answers['GET me/places'] = (_) => jsonResponse({'items': [place.toJson()]});
    await app.open(21);
    expect(find.byKey(const ValueKey('design-saved-0')), findsOneWidget);
    expect(find.byKey(const ValueKey('design-saved-1')), findsNothing);
    expect(find.byIcon(Icons.work_outline), findsOneWidget);
    await app.press('design-saved-0');
    expect(_screen(15), findsOneWidget);
    expect(find.text('لحذف المكان اضغط عليه مطولًا في القائمة'), findsOneWidget);
    await app.press(nuqlaScreens[15]!.actions.firstWhere((a) => a.target == 20).id);
    expect(find.text('لم تتغير أي قيمة'), findsOneWidget);
    expect(app.sent.where((x) => x.startsWith('PUT')), isEmpty);
    await app.close();
  });

  testWidgets('the settings answer every drawn row and say what a change means', (tester) async {
    final app = _App(tester);
    var known = false;
    app.answers.addAll({
      'GET me/preferences': (_) => known
          ? jsonResponse(const Preferences(language: 'ar', pushEnabled: true, marketingEnabled: false).toJson())
          : _problem(503, 'الخدمة متوقفة مؤقتًا', 'unavailable'),
      'PUT me/preferences': (r) => jsonResponse(jsonDecode(r.body) as Map<String, dynamic>),
    });
    await app.open(10);
    // The settings did not load: a press reads them again instead of doing nothing.
    known = true;
    await app.press('design-push');
    expect(find.textContaining('أُوقفت الإشعارات'), findsOneWidget);
    await app.press('design-push');
    expect(find.text('الإشعارات مفعلة الآن'), findsOneWidget);
    await app.press('design-language');
    expect(find.text('تصلك الرسائل والإشعارات بالإنجليزية. شاشات التطبيق بالعربية'), findsOneWidget);
    await app.press('design-app-settings');
    expect(find.text('إعدادات التطبيق هي اللغة والإشعارات في السطرين التاليين'), findsOneWidget);
    await app.press('design-about');
    expect(find.textContaining('نُقلة تطبيق لطلب الرحلات'), findsOneWidget);
    await tester.tap(find.text('إغلاق'));
    await app.press('promo-settings-entry');
    expect(_screen(19), findsOneWidget);
    await app.close();
  });

  testWidgets('a notice opens in full, is marked read once, and leads to its trip and its ticket', (tester) async {
    final app = _App(tester), f = CashFixture(), server = SupportServer(actor);
    final ticket = server.add(1, 'نسيت حقيبتي');
    DateTime? readAt;
    Notice notice(String id, String title, String kind, String resource, String resourceKind) => Notice(
      id: '${id * 8}-1111-4111-8111-111111111111',
      title: title,
      body: 'سطر طويل لا يظهر كله في الصف',
      kind: kind,
      createdAt: f.now,
      readAt: readAt,
      resourceId: resource,
      resourceKind: resourceKind,
    );
    app.answers.addAll({
      'GET notifications': (_) => jsonResponse(
        NoticePage(
          items: [
            notice('1', 'انتهت الرحلة', 'trip', tripId, 'trip'),
            notice('2', 'رد الدعم', 'support', ticket.id, 'ticket'),
            notice('3', 'خصم نهاية الأسبوع', 'broadcast', ticket.id, 'publication'),
          ],
        ).toJson(),
      ),
      for (final id in ['1', '2', '3'])
        'POST notifications/${id * 8}-1111-4111-8111-111111111111/read': (_) {
          readAt = f.now;
          return http.Response('', 204);
        },
      'GET trips/$tripId': (_) => jsonResponse(f.trip('completed', 5).toJson()),
      'GET tickets/${ticket.id}': (_) => jsonResponse(ticket.toJson()),
    });
    await app.open(58);
    await app.press('rider-58-fig-32:2614');
    expect(find.text('سطر طويل لا يظهر كله في الصف'), findsWidgets);
    await tester.tap(find.text('عرض الرحلة'));
    await _until(tester, _screen(9));
    await tester.pumpAndSettle();
    expect(find.text('1,337.50 ر.ي'), findsOneWidget);
    Navigator.of(tester.element(_screen(9))).pop();
    await app._settle();
    // It is read by now, so it is not sent again; the text still opens.
    int marks() => app.sent.where((x) => x.endsWith('/read')).length;
    expect(marks(), 1);
    await app.press('rider-58-fig-32:2616');
    expect(marks(), 1);
    await tester.tap(find.text('عرض التذكرة'));
    await _until(tester, find.text('التفاصيل'));
    await tester.pumpAndSettle();
    // An empty answer is explained where it is written.
    await tester.tap(find.byKey(const ValueKey('ticket-send')));
    await tester.pumpAndSettle();
    expect(find.text('اكتب ردك أولًا'), findsOneWidget);
    expect(app.sent.where((x) => x.endsWith('/messages')), isEmpty);
    await tester.tapAt(const Offset(195, 20));
    await tester.pumpAndSettle();
    // A broadcast leads nowhere.
    await app.press('rider-58-fig-32:2618');
    expect(find.byKey(const ValueKey('change-open')), findsNothing);
    await tester.tap(find.text('إغلاق'));
    await tester.pumpAndSettle();
    await app.close();
  });

  testWidgets('the ticket list announces the tickets it shows and nothing else', (tester) async {
    final app = _App(tester), server = SupportServer(actor);
    server.add(1, 'نسيت حقيبتي');
    app.answers['GET tickets'] = (_) => jsonResponse(TicketPage(items: server.tickets).toJson());
    await app.open(59);
    expect(find.bySemanticsLabel('نسيت حقيبتي'), findsWidgets);
    expect(find.byKey(const ValueKey('support-row-0')), findsOneWidget);
    expect(find.byKey(const ValueKey('support-row-1')), findsNothing);
    await app.close();
  });

  testWidgets('a trip that already has a rating says so once and leaves the form', (tester) async {
    final app = _App(tester), f = CashFixture();
    app.answers.addAll({
      'GET trips': (_) => jsonResponse(TripPage(items: [f.trip('completed', 5)]).toJson()),
      'GET trips/$tripId': (_) => jsonResponse(f.trip('completed', 5).toJson()),
      'POST trips/$tripId/rating': (_) => _problem(409, 'تم تقييم هذه الرحلة مسبقًا', 'state_conflict'),
    });
    await app.open(26);
    await app.press('rider-26-fig-19:2096');
    expect(_screen(9), findsOneWidget);
    final rate = nuqlaScreens[9]!.actions.firstWhere((a) => a.target == 37).id;
    // The fare is not settled yet, and pressing the invoice says when it comes.
    await app.pressDrawn(9, 103, 710);
    expect(find.text('تصدر الفاتورة بعد تأكيد الدفع'), findsOneWidget);
    await app.press(rate);
    await app.press('rating-star-4');
    await app.press(nuqlaScreens[37]!.actions.firstWhere((a) => a.target != null).id);
    expect(find.text('سبق أن قيّمت هذه الرحلة'), findsOneWidget);
    expect(_screen(9), findsOneWidget);
    expect(find.byKey(ValueKey(rate)), findsNothing);
    await app.close();
  });

  testWidgets('a cancelled trip has no invoice and says it', (tester) async {
    final app = _App(tester), f = CashFixture();
    app.answers.addAll({
      'GET trips': (_) => jsonResponse(TripPage(items: [f.trip('cancelled', 2)]).toJson()),
      'GET trips/$tripId': (_) => jsonResponse(f.trip('cancelled', 2).toJson()),
    });
    await app.open(26);
    await app.press('rider-26-fig-19:2096');
    await app.pressDrawn(9, 103, 710);
    expect(find.text('لا فاتورة لرحلة لم تتم'), findsOneWidget);
    await app.close();
  });

  testWidgets('a movement of the wallet shows its icon, and a press adds its time and number', (tester) async {
    final app = _App(tester);
    LedgerEntry entry(int n, String kind, String direction) => LedgerEntry(
      id: '${'$n' * 8}-2222-4222-8222-222222222222',
      amount: const Money(minorUnits: 100000, currency: 'YER'),
      direction: direction,
      kind: kind,
      referenceId: captainId,
      occurredAt: DateTime.utc(2025, 3, 4, 9, 5),
      referenceNumber: 'TX-$n',
    );
    app.answers['GET wallet/entries'] = (_) => jsonResponse(
      LedgerEntryPage(items: [entry(2, 'transfer', 'debit'), entry(1, 'funding', 'credit')]).toJson(),
    );
    await app.open(24);
    expect(find.byIcon(Icons.swap_horiz), findsOneWidget);
    await app.pressDrawn(24, 195, 148);
    expect(find.text('تحويل الرصيد • − 1,000 ر.ي • 4 مارس 2025 • 12:05 • TX-2'), findsOneWidget);
    await app.close();
  });

  testWidgets('asking for news of a trip that has none is answered, and a second booking is explained', (tester) async {
    final app = _App(tester), f = CashFixture();
    app.answers.addAll({
      'POST locations/search': (_) => jsonResponse(AddressPage(items: [address]).toJson()),
      'POST fare-quotes/options': (_) => jsonResponse(FareOptions(quotes: [f.quote]).toJson()),
      'GET me': (_) => jsonResponse(
        const Profile(id: actor, phone: '+967700000001', fullName: 'راكب', status: 'active', version: 1)
            .toJson(),
      ),
      'POST trips': (_) => jsonResponse(f.trip('searching', 1).toJson()),
      'GET trips/$tripId': (_) => jsonResponse(f.trip('searching', 1).toJson()),
    });
    await app.open(2);
    Future<void> search() async {
      await app.press('rider-02-fig-19:1982');
      await tester.enterText(find.byKey(const ValueKey('design-field-query')), 'صنعاء');
      await app.press('design-search-submit');
      await app.press('rider-29-fig-19:2046');
    }

    await search();
    await app.press(nuqlaScreens[4]!.actions.firstWhere((a) => a.target == 22).id);
    await app.press('rider-22-local-4-None-20-754');
    // The chosen way to pay is marked.
    expect(find.text('نقداً'), findsOneWidget);
    await app.press(nuqlaScreens[4]!.actions.firstWhere((a) => a.target == 22).id);
    expect(find.text('الدفع للكابتن • محددة'), findsOneWidget);
    await app.press('rider-22-local-4-None-20-754');
    await app.press(nuqlaScreens[4]!.actions.firstWhere((a) => a.target == 32).id);
    expect(_screen(32), findsOneWidget);
    await app.press('rider-32-fig-19:2080');
    expect(find.text('لا جديد: جاري البحث عن كابتن'), findsOneWidget);
    Navigator.of(tester.element(_screen(32))).popUntil((r) => r.isFirst);
    await app._settle();
    await search();
    expect(_screen(32), findsOneWidget);
    expect(find.text('رحلتك الحالية لم تنته بعد. تحجز غيرها بعد انتهائها'), findsOneWidget);
    await app.close();
  });
}
