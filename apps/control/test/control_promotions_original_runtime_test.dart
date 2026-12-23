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

Money yer(int minor) => Money(minorUnits: minor, currency: 'YER');
Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
const all = ['eng-01.listPromotions', 'eng-01.createPromotion', 'eng-01.updatePromotion', 'cus-02.listCities'];
const sanaa = '11111111-1111-4111-8111-111111111111', aden = '22222222-2222-4222-8222-222222222222';

/// The answer of a sheet or a dialog arrives outside the test's own clock.
Future<void> settle(WidgetTester tester) async {
  for (var i = 0; i < 4; i++) {
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
    await tester.pumpAndSettle();
  }
}

void main() {
  late List<Promotion> offers;
  /// The cities the server says this staff member may create offers in.
  var places = const [sanaa];
  late List<http.Request> sent;
  late int failures;
  var cityReads = 0;
  String id(int n) => '${'abcdef'[n]}0000000-2222-4222-8222-222222222222';
  Promotion offer(int n, String code, {bool enabled = true, int days = 9, int version = 1}) => Promotion(id: id(n), code: code, title: 'خصم 20%', discountBasisPoints: 2000,
      validFrom: DateTime.utc(2026, 12, 1 + n), validTo: DateTime.now().toUtc().add(Duration(days: days)), enabled: enabled, version: version, maximumDiscount: yer(50000), discountKind: 'percentage', eligibility: 'all', cityId: aden);

  Future<void> open(WidgetTester tester, {List<String> permissions = all}) async {
    sent = []; failures = 0; cityReads = 0;
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control', enablePromotions: true, enableSupport: false, baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = controlSession(permissions),
      transport: MockClient((r) async {
        if (r.method == 'GET' && r.url.path == '/api/v1/cities') {
          cityReads++;
          return jsonResponse(const CityPage(items: [City(id: sanaa, name: 'صنعاء', enabled: true), City(id: aden, name: 'عدن', enabled: true)]).toJson());
        }
        if (r.method == 'GET') { expect(r.url.path, '/api/v1/promotions'); return jsonResponse(PromotionPage(items: offers, cityIds: places).toJson()); }
        sent.add(r);
        if (failures > 0) { failures--; throw http.ClientException('lost'); }
        final body = PromotionInput.fromJson(jsonDecode(r.body) as Map<String, dynamic>);
        final old = r.method == 'POST' ? null : offers.firstWhere((p) => r.url.path.endsWith(p.id));
        final saved = Promotion(id: old?.id ?? id(5), code: body.code, title: body.title, discountBasisPoints: body.discountBasisPoints, discountAmount: body.discountAmount, validFrom: body.validFrom,
            validTo: body.validTo, enabled: body.enabled, version: (old?.version ?? 0) + 1, maximumDiscount: body.maximumDiscount, discountKind: body.discountKind, eligibility: body.eligibility, cityId: body.cityId);
        offers = [for (final p in offers) if (p.id != saved.id) p, saved];
        return jsonResponse(saved.toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 26, home: 26, dependencies: deps));
    await ready(tester, screen(26));
  }
  Future<void> toOffers(WidgetTester tester) async {
    await tapKey(tester, 'control-26-local-10-18-20-83');
    await ready(tester, screen(18));
  }
  Future<void> pick(WidgetTester tester, String label) async {
    await ready(tester, find.text(label)); await tester.pumpAndSettle();
    await tester.tap(find.text(label)); await settle(tester);
  }
  Future<void> type(WidgetTester tester, String key, String text) => tester.enterText(find.byKey(ValueKey('design-field-$key')), text);

  testWidgets('an offer is written on the original form, confirmed, and repeated with one key after a lost reply', (tester) async {
    offers = [];
    await open(tester);
    await toOffers(tester);
    await ready(tester, find.text('لا توجد عروض بعد'));
    expect(find.text('NUQLA20'), findsNothing);
    await tapKey(tester, 'control-18-fig-19:2316');
    await ready(tester, screen(32));
    const publish = 'control-32-fig-32:2882';
    await tapKey(tester, publish);
    await ready(tester, find.textContaining('اكتب رمزًا'));
    await type(tester, 'promo-code', 'friday');
    await tapKey(tester, 'promo-kind');
    await pick(tester, 'مبلغ ثابت لأول رحلة');
    expect(find.text('للنسبة المئوية فقط'), findsOneWidget);
    await type(tester, 'promo-value', '٣٠٠');
    await tapKey(tester, 'promo-end');
    await tester.tap(find.text('OK').evaluate().isEmpty ? find.byType(TextButton).last : find.text('OK')); await settle(tester);
    expect(sent, isEmpty);
    failures = 1;
    for (var i = 0; i < 2; i++) {
      await tapKey(tester, publish);
      await ready(tester, find.byKey(const ValueKey('change-publish')));
      expect(find.text('خصم 300 ر.ي لأول رحلة'), findsOneWidget);
      // One city: no question, and the confirmation names it.
      expect(find.text('يسري في صنعاء فقط'), findsOneWidget);
      await tapKey(tester, 'change-publish');
      await ready(tester, i == 0 ? screen(32) : screen(18));
    }
    expect(sent, hasLength(2));
    final body = jsonDecode(sent.last.body) as Map;
    expect(body['code'], 'FRIDAY'); expect(body['discountKind'], 'fixed'); expect(body['eligibility'], 'firstTrip');
    expect(body['discountAmount'], yer(30000).toJson()); expect(body.containsKey('maximumDiscount'), isFalse);
    // The last day ends at midnight in Yemen; the offer goes to the staff member's own city.
    expect(DateTime.parse(body['validTo'] as String).hour, 21);
    expect(body['cityId'], sanaa);
    await ready(tester, find.text('خصم 300 ر.ي لأول رحلة • نشط'));
  });

  testWidgets('a code already used is refused before the city and the review', (tester) async {
    offers = [offer(1, 'NUQLA20')];
    await open(tester);
    await toOffers(tester);
    await ready(tester, find.text('NUQLA20'));
    await tapKey(tester, 'control-18-fig-19:2316');
    await ready(tester, screen(32));
    await type(tester, 'promo-code', ' nuqla20 ');
    await type(tester, 'promo-value', '10');
    await tapKey(tester, 'promo-end');
    await tester.tap(find.text('OK').evaluate().isEmpty ? find.byType(TextButton).last : find.text('OK')); await settle(tester);
    await tapKey(tester, 'control-32-fig-32:2882');
    await ready(tester, find.text('رمز العرض مستخدم بالفعل. اختر رمزًا آخر'));
    expect(find.byType(AlertDialog), findsNothing);
    expect(sent, isEmpty);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('offers are paged by three, and one is stopped or edited with its version', (tester) async {
    offers = [offer(0, 'AAA'), offer(1, 'BBB', enabled: false), offer(2, 'CCC', days: -1), offer(3, 'DDD', version: 4)];
    await open(tester);
    await toOffers(tester);
    await ready(tester, find.text('DDD'));
    expect(find.text('خصم 20% • نشط'), findsNWidgets(2));
    expect(find.text('CCC'), findsNothing);
    await tester.fling(screen(18), const Offset(0, -200), 1000); await tester.pumpAndSettle();
    expect(find.text('CCC'), findsOneWidget);
    expect(find.text('خصم 20% • منتهٍ'), findsOneWidget);
    await tester.fling(screen(18), const Offset(0, 200), 1000); await tester.pumpAndSettle();
    await tapKey(tester, 'control-18-fig-19:2310');
    await pick(tester, 'إيقاف العرض');
    await tapKey(tester, 'change-toggle');
    await ready(tester, find.text('أُوقف العرض'));
    expect(sent.single.headers['if-match'], contains('4'));
    expect((jsonDecode(sent.single.body) as Map)['enabled'], isFalse);
    // Stopping and editing keep the offer in its own city.
    expect((jsonDecode(sent.single.body) as Map)['cityId'], aden);
    await ready(tester, find.text('AAA'));
    await tapKey(tester, 'control-18-fig-19:2310');
    await pick(tester, 'تعديل العرض');
    await ready(tester, screen(32));
    expect(find.text('حفظ العرض'), findsOneWidget);
    await type(tester, 'promo-value', '25');
    await type(tester, 'promo-max', '');
    await tapKey(tester, 'control-32-fig-32:2882');
    await ready(tester, find.text('دون حد أقصى للخصم'));
    await tapKey(tester, 'change-publish');
    await ready(tester, screen(18));
    final body = jsonDecode(sent.last.body) as Map;
    expect(body['discountBasisPoints'], 2500); expect(body['code'], 'AAA');
    expect(DateTime.parse(body['validFrom'] as String), DateTime.utc(2026, 12, 1));
    expect(body['cityId'], aden);
  });

  Future<void> writeNew(WidgetTester tester) async {
    await toOffers(tester);
    await ready(tester, find.text('لا توجد عروض بعد'));
    await tapKey(tester, 'control-18-fig-19:2316');
    await ready(tester, screen(32));
    await type(tester, 'promo-code', 'CITY');
    await type(tester, 'promo-value', '10');
    await tapKey(tester, 'promo-end');
    await tester.tap(find.text('OK').evaluate().isEmpty ? find.byType(TextButton).last : find.text('OK')); await settle(tester);
    await tapKey(tester, 'control-32-fig-32:2882');
  }

  testWidgets('the owner chooses the city of a new offer by name, and nothing is sent until they do', (tester) async {
    offers = []; places = const [sanaa, aden];
    addTearDown(() => places = const [sanaa]);
    await open(tester);
    await writeNew(tester);
    await ready(tester, find.text('المدينة التي يسري فيها العرض'));
    expect(find.text('صنعاء'), findsOneWidget);
    expect(find.byKey(const ValueKey('change-publish')), findsNothing);
    // Closing the sheet keeps the form and sends nothing.
    await tester.tapAt(const Offset(195, 60)); await settle(tester);
    expect(find.text('المدينة التي يسري فيها العرض'), findsNothing);
    expect(screen(32), findsOneWidget);
    expect(sent, isEmpty);
    await tapKey(tester, 'control-32-fig-32:2882');
    await pick(tester, 'عدن');
    await ready(tester, find.byKey(const ValueKey('change-publish')));
    expect(find.text('يسري في عدن فقط'), findsOneWidget);
    await tapKey(tester, 'change-publish');
    await ready(tester, screen(18));
    expect((jsonDecode(sent.single.body) as Map)['cityId'], aden);
    expect(cityReads, greaterThan(0));
  });

  testWidgets('when city names cannot be read the owner still chooses, by an unnamed city', (tester) async {
    offers = []; places = const [sanaa, aden];
    addTearDown(() => places = const [sanaa]);
    await open(tester, permissions: const ['eng-01.listPromotions', 'eng-01.createPromotion', 'eng-01.updatePromotion']);
    await writeNew(tester);
    await ready(tester, find.text('المدينة التي يسري فيها العرض'));
    expect(cityReads, 0);
    expect(find.text('مدينة غير مسمّاة'), findsNWidgets(2));
    await tester.tap(find.text('مدينة غير مسمّاة').last); await settle(tester);
    await ready(tester, find.byKey(const ValueKey('change-publish')));
    await tapKey(tester, 'change-publish');
    await ready(tester, screen(18));
    expect((jsonDecode(sent.single.body) as Map)['cityId'], aden);
  });

  testWidgets('staff without a city cannot place a new offer and nothing is sent', (tester) async {
    offers = []; places = const [];
    addTearDown(() => places = const [sanaa]);
    await open(tester);
    await writeNew(tester);
    await ready(tester, find.text('لا توجد مدينة يمكنك نشر العروض فيها'));
    expect(find.byKey(const ValueKey('change-publish')), findsNothing);
    expect(sent, isEmpty);
  });

  testWidgets('without permission the offers stay closed or read only', (tester) async {
    offers = [offer(0, 'AAA')];
    await open(tester, permissions: const []);
    await tapKey(tester, 'control-26-local-10-18-20-83');
    expect(screen(18), findsNothing);
    await tester.pumpWidget(const SizedBox());
    await open(tester, permissions: const ['eng-01.listPromotions']);
    await toOffers(tester);
    await ready(tester, find.text('AAA'));
    await tapKey(tester, 'control-18-fig-19:2310');
    expect(find.text('ليست لديك صلاحية تعديل العروض'), findsOneWidget);
    await tapKey(tester, 'control-18-fig-19:2316');
    expect(screen(32), findsNothing);
  });
}
