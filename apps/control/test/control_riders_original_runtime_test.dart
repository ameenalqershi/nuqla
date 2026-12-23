import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, jsonResponse, tapKey;
import 'control_trip_original_runtime_test.dart' show controlSession, ready, actualTrip, riderId;

Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
const cityId = 'c2000000-1111-4111-8111-111111111111';
const all = ['cus-01.listRiders', 'cus-01.getRider', 'id-02.changeRiderAccount', 'trp-01.listTrips', 'trp-01.getTrip', 'eng-02.listTickets',
  'cap-01.listCaptains', 'cap-01.getCaptainById', 'pay-01.getRiderWallet'];

void main() {
  late List<http.Request> sent;
  late List<Uri> reads;
  var status = 'active', version = 4;
  http.Response? refusal;
  RiderAdminSummary rider(String id, String name, int trips) => RiderAdminSummary(tripCount: trips, cancelledTripCount: 2, openTicketCount: 1,
    referenceNumber: 'R-1A2B3C4D', profile: Profile(id: id, fullName: name, phone: '+967770000001', status: id == riderId ? status : 'active', version: version));
  Map<String, String> last(String path) => reads.lastWhere((u) => u.path == '/api/v1$path').queryParameters;

  Future<void> open(WidgetTester tester, {List<String> grants = all}) async {
    sent = []; reads = []; status = 'active'; version = 4; refusal = null;
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control', enableControlRiders: true, enableControlTripRead: true, enableControlCaptains: true, enableSupport: true,
      documentKindLabels: const {'id': 'الهوية الشخصية'}, suspensionReasons: const {'misconduct': 'سلوك غير لائق'},
      baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = controlSession(grants),
      transport: MockClient((r) async {
        final path = r.url.path.replaceFirst('/api/v1', '');
        if (r.method == 'POST') {
          sent.add(r);
          if (refusal case final refused?) return refused;
          status = (jsonDecode(r.body) as Map)['action'] == 'suspend' ? 'suspended' : 'active'; version++;
          return jsonResponse(rider(riderId, 'راكب حقيقي', 28).profile.toJson());
        }
        reads.add(r.url);
        return switch (path) {
          '/riders' => jsonResponse(RiderAdminSummaryPage(items: r.url.queryParameters['status'] == 'suspended' ? [] : [rider(riderId, 'راكب حقيقي', 28)]).toJson()),
          '/riders/$riderId' => jsonResponse(rider(riderId, 'راكب حقيقي', 28).toJson()),
          '/riders/$riderId/wallet' => jsonResponse(Wallet(id: riderId, available: const Money(minorUnits: 2500000, currency: 'YER'), held: const Money(minorUnits: 50000, currency: 'YER'), version: 4, updatedAt: DateTime.utc(2026)).toJson()),
          '/trips' => jsonResponse(TripPage(items: [actualTrip()]).toJson()),
          '/tickets' => jsonResponse(const TicketPage(items: []).toJson()),
          '/captains' => jsonResponse(const CaptainPage(items: []).toJson()),
          '/geography/cities' || '/cities' => jsonResponse(const CityPage(items: [City(id: cityId, name: 'صنعاء', enabled: true)]).toJson()),
          _ => http.Response('', 503),
        };
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 26, dependencies: deps));
    await ready(tester, screen(26));
  }
  Future<void> choose(WidgetTester tester, String action, String option) async {
    await tapKey(tester, action);
    await ready(tester, find.widgetWithText(ListTile, option));
    await tester.tap(find.widgetWithText(ListTile, option)); await tester.pumpAndSettle();
  }

  testWidgets('original 09 and 10 show real customers and lead to their trips and tickets', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-26-fig-19:2370'); await ready(tester, screen(9));
    await ready(tester, find.text('نشط • 28 رحلة'));
    expect(last('/riders'), {'limit': '3'});
    for (final sample in ['أحمد محمد', 'نور علي', 'محمد سالم']) { expect(find.text(sample), findsNothing); }
    await tapKey(tester, 'control-09-fig-19:2250'); await ready(tester, screen(10));
    for (final text in ['راكب حقيقي', 'ID: R-1A2B3C4D • نشط', '25,000 ر.ي', '28 رحلة • 2 ملغاة', 'تذكرة مفتوحة', 'تعليق الحساب']) {
      expect(find.text(text), findsOneWidget);
    }
    expect(find.text('YER 25,000'), findsNothing);
    await tapKey(tester, 'control-10-fig-19:2256');
    expect(screen(10), findsOneWidget);
    await tapKey(tester, 'control-10-fig-19:2258'); await ready(tester, screen(3));
    expect(last('/trips')['riderId'], riderId);
    await ready(tester, find.text('راكب حقيقي'));
    await tapKey(tester, 'control-03-fig-32:2816'); await ready(tester, screen(62));
    expect(find.text('اليوم'), findsNothing);
    await choose(tester, 'control-filter-city', 'صنعاء');
    await choose(tester, 'control-filter-status', 'مكتملة');
    await choose(tester, 'control-filter-period', 'آخر 7 أيام');
    await tapKey(tester, 'control-62-fig-32:2928'); await ready(tester, screen(3));
    await ready(tester, find.text('راكب حقيقي • صنعاء • مكتملة • آخر 7 أيام'));
    final query = last('/trips');
    expect([query['riderId'], query['cityId'], query['status']], [riderId, cityId, 'completed']);
    expect(DateTime.parse(query['from']!).toUtc().hour, 21);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 10 opens only the tickets of this customer', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-26-fig-19:2370'); await ready(tester, find.text('راكب حقيقي'));
    await tapKey(tester, 'control-09-fig-19:2250'); await ready(tester, screen(10));
    await tapKey(tester, 'control-10-fig-19:2260'); await ready(tester, screen(19));
    await ready(tester, find.text('تذاكر راكب حقيقي فقط'));
    expect(last('/tickets')['requesterId'], riderId);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 65 searches customers and can be reset', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-26-fig-19:2370'); await ready(tester, find.text('راكب حقيقي'));
    await tapKey(tester, 'control-09-local-4-65-20-343'); await ready(tester, screen(65));
    expect(find.text('بحث وتصفية العملاء'), findsOneWidget);
    await choose(tester, 'control-filter-status', 'موقوف');
    await tapKey(tester, 'control-filter-query');
    await ready(tester, find.byKey(const ValueKey('change-value')));
    await tester.enterText(find.byKey(const ValueKey('change-value')), '  سالم  علي ');
    await tester.tap(find.byKey(const ValueKey('change-next'))); await tester.pumpAndSettle();
    await tapKey(tester, 'control-65-fig-32:2934'); await ready(tester, screen(54));
    expect(last('/riders'), {'limit': '3', 'status': 'suspended', 'query': 'سالم علي'});
    // Its button opens the same filter with the same choices.
    await tapKey(tester, 'control-54-fig-32:2910'); await ready(tester, screen(65));
    expect(find.text('سالم علي'), findsOneWidget);
    Navigator.of(tester.element(screen(65))).pop();
    await ready(tester, find.text('لا توجد نتائج'));
    expect(find.text('موقوف • سالم علي'), findsOneWidget);
    await tapKey(tester, 'control-09-local-4-65-20-343'); await ready(tester, screen(65));
    await tapKey(tester, 'control-filter-reset');
    await ready(tester, find.text('مُسحت كل الاختيارات'));
    await tapKey(tester, 'control-filter-reset');
    await ready(tester, find.text('لا توجد اختيارات لمسحها'));
    await tapKey(tester, 'control-65-fig-32:2934'); await ready(tester, find.text('راكب حقيقي'));
    expect(last('/riders'), {'limit': '3'});
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 39 and 48 suspend a customer after review', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-26-fig-19:2370'); await ready(tester, find.text('راكب حقيقي'));
    await tapKey(tester, 'control-09-fig-19:2250'); await ready(tester, screen(10));
    version = 9; // The customer edited their profile meanwhile.
    await tapKey(tester, 'control-10-fig-19:2262'); await ready(tester, screen(39));
    expect(find.text('تعليق حساب العميل'), findsOneWidget);
    expect(find.text('العميل'), findsOneWidget);
    await choose(tester, 'control-39-reason', 'سلوك غير لائق');
    await choose(tester, 'control-39-period', '24 ساعة');
    await tapKey(tester, 'control-39-local-1-48-20-754'); await ready(tester, find.text('تعليق حساب عميل'));
    expect(sent, isEmpty);
    await tapKey(tester, 'control-48-fig-32:2890'); await ready(tester, screen(55));
    expect(sent.single.url.path, '/api/v1/riders/$riderId/account-actions');
    expect(sent.single.headers['if-match'], '"9"');
    await tapKey(tester, 'control-55-fig-32:2986'); await ready(tester, screen(10));
    await ready(tester, find.text('إعادة تفعيل الحساب'));
    expect(find.text('ID: R-1A2B3C4D • موقوف'), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 48 tells the desk why the server refused a suspension', (tester) async {
    await open(tester);
    refusal = http.Response.bytes(utf8.encode(jsonEncode({'type': 'https://httpstatuses.com/409', 'title': 'لدى العميل رحلة أو طلب جارٍ. ألغه أولًا.',
      'status': 409, 'code': 'state_conflict', 'traceId': '0HN-test'})), 409, headers: {'content-type': 'application/problem+json'});
    await tapKey(tester, 'control-26-fig-19:2370'); await ready(tester, find.text('راكب حقيقي'));
    await tapKey(tester, 'control-09-fig-19:2250'); await ready(tester, screen(10));
    await tapKey(tester, 'control-10-fig-19:2262'); await ready(tester, screen(39));
    await choose(tester, 'control-39-reason', 'سلوك غير لائق');
    await choose(tester, 'control-39-period', '24 ساعة');
    await tapKey(tester, 'control-39-local-1-48-20-754'); await ready(tester, find.text('تعليق حساب عميل'));
    await tapKey(tester, 'control-48-fig-32:2890');
    await ready(tester, find.text('لدى العميل رحلة أو طلب جارٍ. ألغه أولًا.'));
    expect(sent.single.url.path, '/api/v1/riders/$riderId/account-actions');
    expect(screen(48), findsOneWidget);
    expect(screen(55), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 65 filters captains by duty and documents', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-26-fig-19:2368'); await ready(tester, screen(6));
    await tapKey(tester, 'control-06-fig-32:2818'); await ready(tester, screen(65));
    expect(find.text('بحث وتصفية الكباتن'), findsOneWidget);
    expect(find.text('صنعاء'), findsNothing);
    await choose(tester, 'control-filter-status', 'في رحلة');
    await choose(tester, 'control-filter-documents', 'وثائق منتهية');
    await tapKey(tester, 'control-65-fig-32:2934'); await ready(tester, screen(67));
    await ready(tester, find.text('في رحلة • وثائق منتهية'));
    expect(last('/captains'), {'limit': '4', 'availability': 'busy', 'documentStatus': 'expired'});
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 11 opens the captains whose documents expired', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-26-fig-19:2368'); await ready(tester, screen(6));
    await tapKey(tester, 'control-06-fig-19:2238'); await ready(tester, screen(11));
    await tapKey(tester, 'control-11-fig-32:2838'); await ready(tester, screen(67));
    await ready(tester, find.text('وثائق منتهية'));
    expect(last('/captains')['documentStatus'], 'expired');
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('without the permissions nothing personal is read', (tester) async {
    await open(tester, grants: ['trp-01.listTrips']);
    await tapKey(tester, 'control-26-fig-19:2370');
    await ready(tester, find.textContaining('إدارة العملاء خارج صلاحياتك'));
    await tapKey(tester, 'control-50-fig-32:2894');
    await ready(tester, screen(26));
    expect(reads.where((u) => u.path.contains('riders')), isEmpty);
    await tester.pumpWidget(const SizedBox());
  });
}
