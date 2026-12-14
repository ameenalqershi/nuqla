import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_app/src/geography/application/confirmed_pickup_controller.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'package:nuqla_rider/features/design/generated/screen_01.dart';

class MemoryVault implements SessionVault {
  Session? value;
  @override
  Future<Session?> read() async => value;
  @override
  Future<void> write(Session session) async {
    value = session;
  }

  @override
  Future<void> clear() async {
    value = null;
  }
}

const actor = '11111111-1111-4111-8111-111111111111';
const challenge = '22222222-2222-4222-8222-222222222222';
const addressId = '33333333-3333-4333-8333-333333333333';
const placeId = '44444444-4444-4444-8444-444444444444';
final address = Address(
  id: addressId,
  label: 'صنعاء',
  formattedAddress: 'شارع حدة، صنعاء',
  point: const GeoPoint(latitude: 15.33, longitude: 44.2),
);
Session session() => Session(
  accessToken: 'access-token-verified',
  refreshToken: 'refresh-token-verified',
  expiresAt: DateTime.now().toUtc().add(const Duration(minutes: 15)),
  actorId: actor,
  role: 'rider',
  permissions: [],
);
http.Response jsonResponse(Object value) => http.Response(
  jsonEncode(value),
  200,
  headers: {'content-type': 'application/json; charset=utf-8'},
);
Future<void> tapKey(WidgetTester t, String id) async {
  await t.pumpAndSettle();
  final button = find.byKey(ValueKey(id));
  final c = t.element(button);
  ScaffoldMessenger.maybeOf(c)?.clearSnackBars();
  await t.pumpAndSettle();
  await t.runAsync(() async {
    await t.tap(button);
    await t.pump();
    await t.pump(const Duration(milliseconds: 200));
    await Future<void>.delayed(const Duration(milliseconds: 100));
  });
  await t.pumpAndSettle();
}

void main() {
  testWidgets(
    'original rider screens drive real client authentication, not a substitute page',
    (tester) async {
      await tester.binding.setSurfaceSize(const Size(390, 844));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      final requests = <http.Request>[];
      final vault = MemoryVault();
      final savedPlaces = <SavedPlace>[];
      var userProfile = Profile(
        id: actor,
        fullName: 'اسم العميل',
        phone: '+967777123456',
        email: 'rider@example.com',
        status: 'active',
        version: 1,
      );
      final deps = AppDependencies(
        role: 'rider',
        baseUri: Uri.parse('https://api.test'),
        vault: vault,
        transport: MockClient((r) async {
          requests.add(r);
          switch (r.url.path) {
            case '/api/v1/auth/otp':
              expect(jsonDecode(r.body)['phone'], '+967777123456');
              return jsonResponse({
                'challengeId': challenge,
                'expiresAt': DateTime.now()
                    .toUtc()
                    .add(const Duration(minutes: 5))
                    .toIso8601String(),
                'resendAfter': DateTime.now()
                    .toUtc()
                    .add(const Duration(seconds: 60))
                    .toIso8601String(),
              });
            case '/api/v1/auth/otp/verify':
              expect(jsonDecode(r.body)['code'], '123456');
              expect(jsonDecode(r.body)['challengeId'], challenge);
              return jsonResponse(session().toJson());
            case '/api/v1/auth/admin':
              expect(jsonDecode(r.body), {
                'email': 'admin@example.com',
                'password': 'strong-password',
                'otpCode': '123456',
              });
              return jsonResponse(session().toJson());
            case '/api/v1/me':
              if (r.method == 'PUT') {
                final body = jsonDecode(r.body);
                expect(body['fullName'], 'اسم محدث');
                expect(r.headers['If-Match'], '1');
                userProfile = Profile(
                  id: actor,
                  fullName: 'اسم محدث',
                  phone: '+967777123456',
                  email: 'rider@example.com',
                  status: 'active',
                  version: 2,
                );
              }
              return jsonResponse(userProfile.toJson());
            case '/api/v1/me/places':
              if (r.method == 'POST') {
                final body = jsonDecode(r.body);
                expect(body['label'], 'مكان الاختبار');
                expect(body['address']['point']['latitude'], 15.33);
                expect(r.headers['Idempotency-Key'], isNotEmpty);
                savedPlaces.add(
                  SavedPlace(
                    id: placeId,
                    kind: 'other',
                    label: 'مكان الاختبار',
                    address: address,
                    version: 1,
                  ),
                );
                return jsonResponse(savedPlaces.single.toJson());
              }
              return jsonResponse({
                'items': savedPlaces.map((p) => p.toJson()).toList(),
              });
            case '/api/v1/me/places/$placeId':
              if (r.method == 'PUT') {
                expect(r.headers['If-Match'], '1');
                expect(jsonDecode(r.body)['label'], 'مكان محدث');
                savedPlaces[0] = SavedPlace(
                  id: placeId,
                  kind: 'other',
                  label: 'مكان محدث',
                  address: address,
                  version: 2,
                );
                return jsonResponse(savedPlaces.single.toJson());
              }
              expect(r.method, 'DELETE');
              expect(r.headers['If-Match'], '2');
              savedPlaces.clear();
              return http.Response('', 204);
            case '/api/v1/locations/search':
              expect(jsonDecode(r.body)['query'], 'صنعاء');
              return jsonResponse(AddressPage(items: [address]).toJson());
            default:
              throw StateError(r.url.path);
          }
        }),
      );
      addTearDown(deps.dispose);
      await tester.pumpWidget(
        NuqlaRuntimeApp(
          role: 'rider',
          screens: nuqlaScreens,
          start: 1,
          home: 2,
          dependencies: deps,
        ),
      );
      await tester.pumpAndSettle();
      expect(find.byType(RiderScreen01), findsOneWidget);
      await tapKey(tester, 'rider-01-fig-19:1974');
      expect(find.byKey(const ValueKey('screen-11')), findsOneWidget);
      await tapKey(tester, 'rider-11-fig-19:1976');
      expect(requests, isEmpty);
      await tester.enterText(
        find.byKey(const ValueKey('design-field-phone')),
        '777123456',
      );
      await tapKey(tester, 'rider-11-fig-19:1976');
      expect(
        deps.auth.error,
        isNull,
        reason: 'requests: ${requests.map((r) => r.url.path).toList()}',
      );
      expect(
        deps.auth.challenge,
        isNotNull,
        reason:
            'requests: ${requests.map((r) => r.url.path).toList()}, busy: ${deps.auth.busy}, errors: ${find.byType(SnackBar).evaluate().map((e) => e.widget).toList()}',
      );
      expect(find.byKey(const ValueKey('screen-12')), findsOneWidget);
      await tester.enterText(
        find.byKey(const ValueKey('design-field-otp')),
        '123456',
      );
      await tapKey(tester, 'rider-12-fig-19:1978');
      expect(find.byKey(const ValueKey('screen-2')), findsOneWidget);
      expect(vault.value?.actorId, actor);
      await tester.runAsync(() async {
        await Future<void>.delayed(const Duration(milliseconds: 100));
      });
      await tester.pumpAndSettle();
      await tapKey(tester, 'rider-02-fig-19:1980');
      await tapKey(tester, 'rider-31-fig-19:1988');
      await tester.runAsync(() async {
        await Future<void>.delayed(const Duration(milliseconds: 250));
      });
      await tester.pumpAndSettle();
      await tapKey(tester, 'rider-08-fig-32:2540');
      await tester.runAsync(() async {
        await Future<void>.delayed(const Duration(milliseconds: 100));
      });
      await tester.pumpAndSettle();
      expect(
        find.byKey(const ValueKey('screen-13')),
        findsOneWidget,
        reason: 'requests: ${requests.map((r) => r.url.path).toList()}',
      );
      expect(
        tester
            .widget<TextField>(find.byKey(const ValueKey('design-field-name')))
            .controller!
            .text,
        'اسم العميل',
      );
      await tester.enterText(
        find.byKey(const ValueKey('design-field-name')),
        'اسم محدث',
      );
      await tapKey(tester, 'rider-13-fig-32:2548');
      expect(userProfile.fullName, 'اسم محدث');
      expect(find.byKey(const ValueKey('screen-8')), findsOneWidget);
      await tapKey(tester, 'rider-08-fig-19:2002');
      await tester.runAsync(() async {
        await Future<void>.delayed(const Duration(milliseconds: 100));
      });
      await tester.pumpAndSettle();
      expect(
        find.byKey(const ValueKey('screen-47')),
        findsOneWidget,
        reason:
            'requests: ${requests.map((r) => r.url.path).toList()}, screens: ${tester.widgetList<Scaffold>(find.byType(Scaffold)).map((s) => s.key).toList()}',
      );
      await tapKey(tester, 'rider-47-fig-32:2586');
      await tester.enterText(
        find.byKey(const ValueKey('design-field-place-label')),
        'مكان الاختبار',
      );
      await tapKey(tester, 'design-select-address');
      await tester.enterText(
        find.byKey(const ValueKey('design-field-query')),
        'صنعاء',
      );
      await tapKey(tester, 'design-search-submit');
      expect(find.byKey(const ValueKey('screen-29')), findsOneWidget);
      await tapKey(tester, 'rider-29-fig-19:2046');
      expect(find.byKey(const ValueKey('screen-16')), findsOneWidget);
      await tapKey(tester, 'rider-16-fig-19:2042');
      await tester.runAsync(() async {
        await Future<void>.delayed(const Duration(milliseconds: 100));
      });
      await tester.pumpAndSettle();
      expect(savedPlaces, hasLength(1));
      expect(find.byKey(const ValueKey('screen-21')), findsOneWidget);
      expect(find.text('مكان الاختبار'), findsOneWidget);
      await tapKey(tester, 'design-saved-0');
      expect(find.byKey(const ValueKey('screen-16')), findsOneWidget);
      await tester.enterText(
        find.byKey(const ValueKey('design-field-place-label')),
        'مكان محدث',
      );
      await tapKey(tester, 'rider-16-fig-19:2042');
      expect(savedPlaces.single.version, 2);
      await tester.runAsync(() async {
        await Future<void>.delayed(const Duration(milliseconds: 100));
      });
      await tester.pumpAndSettle();
      expect(find.text('مكان محدث'), findsOneWidget);
      await tester.longPress(find.byKey(const ValueKey('design-saved-0')));
      await tester.pumpAndSettle();
      expect(requests.where((r) => r.method == 'DELETE'), isEmpty);
      await tester.tap(find.text('إلغاء'));
      await tester.pumpAndSettle();
      expect(requests.where((r) => r.method == 'DELETE'), isEmpty);
      await tester.longPress(find.byKey(const ValueKey('design-saved-0')));
      await tester.pumpAndSettle();
      await tester.runAsync(() async {
        await tester.tap(find.widgetWithText(TextButton, 'حذف'));
        await tester.pump();
        await Future<void>.delayed(const Duration(milliseconds: 100));
      });
      await tester.pumpAndSettle();
      expect(savedPlaces, isEmpty);
      expect(requests.where((r) => r.method == 'DELETE'), hasLength(1));
      expect(find.byKey(const ValueKey('screen-47')), findsOneWidget);
      expect(tester.takeException(), isNull);
      await tester.pumpWidget(const SizedBox());
    },
  );
  testWidgets(
    'original destination selection cannot quote or book without pickup',
    (tester) async {
      await tester.binding.setSurfaceSize(const Size(390, 844));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      final requests = <http.Request>[];
      final vault = MemoryVault()..value = session();
      final deps = AppDependencies(
        role: 'rider',
        baseUri: Uri.parse('https://api.test'),
        vault: vault,
        transport: MockClient((r) async {
          requests.add(r);
          expect(r.headers['authorization'], 'Bearer access-token-verified');
          switch (r.url.path) {
            case '/api/v1/me/places':
              return jsonResponse({'items': []});
            case '/api/v1/locations/search':
              expect(jsonDecode(r.body)['query'], 'صنعاء');
              return jsonResponse(AddressPage(items: [address]).toJson());
            default:
              throw StateError('Unexpected request: ${r.url.path}');
          }
        }),
      );
      addTearDown(deps.dispose);
      await tester.pumpWidget(
        NuqlaRuntimeApp(
          role: 'rider',
          screens: nuqlaScreens,
          start: 1,
          home: 2,
          dependencies: deps,
        ),
      );
      await tester.pumpAndSettle();
      expect(find.byKey(const ValueKey('screen-2')), findsOneWidget);
      await tapKey(tester, 'rider-02-fig-19:1982');
      await tester.enterText(
        find.byKey(const ValueKey('design-field-query')),
        'صنعاء',
      );
      await tapKey(tester, 'design-search-submit');
      expect(find.byKey(const ValueKey('screen-29')), findsOneWidget);
      await tapKey(tester, 'rider-29-fig-19:2046');
      expect(find.byKey(const ValueKey('screen-4')), findsNothing);
      expect(find.byKey(const ValueKey('screen-5')), findsNothing);
      expect(find.byKey(const ValueKey('screen-6')), findsNothing);
      expect(
        requests.where((r) => r.url.path == '/api/v1/locations/search'),
        hasLength(1),
      );
      expect(
        requests.where(
          (r) =>
              r.url.path.contains('fare-quotes') ||
              r.url.path.contains('bookings'),
        ),
        isEmpty,
      );
      expect(tester.takeException(), isNull);
      await tester.pumpWidget(const SizedBox());
    },
  );
  testWidgets(
    'original rider fare slots use MAP confirmed canonical pickup, retry and gate booking',
    (tester) async {
      await tester.binding.setSurfaceSize(const Size(390, 844));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      final requests = <http.Request>[];
      final vault = MemoryVault()..value = session();
      const economy = '55555555-5555-4555-8555-555555555555';
      const taxi = '66666666-6666-4666-8666-666666666666';
      const family = '77777777-7777-4777-8777-777777777777';
      final pickup = Address(
        id: '88888888-8888-4888-8888-888888888888',
        label: 'نقطة الانطلاق المؤكدة',
        formattedAddress: 'عنوان الانطلاق',
        point: const GeoPoint(latitude: 15.34, longitude: 44.21),
      );
      var fareCalls = 0;
      var pickupCalls = 0;
      var reverseCalls = 0;
      const selectedPin = GeoPoint(latitude: 15.339, longitude: 44.209);
      late final ConfirmedPickupController pickupController;
      FareQuote quote(
        String id,
        String category,
        int minor,
        int seats,
        int eta,
      ) => FareQuote(
        id: id,
        categoryId: category,
        categoryName: 'Catalog category',
        seats: seats,
        amount: Money(minorUnits: minor, currency: 'YER'),
        distanceMeters: 1500,
        durationSeconds: 90,
        pickupEtaMinSeconds: eta,
        pickupEtaMaxSeconds: eta + 60,
        available: true,
        expiresAt: DateTime.now().toUtc().add(const Duration(minutes: 5)),
        tariffVersion: 2,
      );
      final deps = AppDependencies(
        role: 'rider',
        baseUri: Uri.parse('https://api.test'),
        vault: vault,
        riderFareQualification: RiderFareQualification(
          economyCategoryId: economy,
          taxiCategoryId: taxi,
          familyCategoryId: family,
          confirmedPickup: (current) async {
            expect(current.actorId, actor);
            expect(current.accessToken, 'access-token-verified');
            pickupCalls++;
            return pickupController.confirmedPickup(current);
          },
        ),
        transport: MockClient((r) async {
          requests.add(r);
          expect(r.headers['authorization'], 'Bearer access-token-verified');
          switch (r.url.path) {
            case '/api/v1/me/places':
              return jsonResponse({'items': []});
            case '/api/v1/locations/search':
              expect(jsonDecode(r.body)['query'], 'صنعاء');
              return jsonResponse(AddressPage(items: [address]).toJson());
            case '/api/v1/locations/reverse':
              reverseCalls++;
              expect(jsonDecode(r.body), selectedPin.toJson());
              return jsonResponse(pickup.toJson());
            case '/api/v1/fare-quotes/options':
              expect(r.method, 'POST');
              expect(
                jsonDecode(r.body),
                FareRequest(pickup: pickup, destination: address).toJson(),
              );
              fareCalls++;
              if (fareCalls == 1)
                return jsonResponse(FareOptions(quotes: []).toJson());
              if (fareCalls == 2) return http.Response('unavailable', 503);

              return jsonResponse(
                FareOptions(
                  quotes: [
                    quote(
                      '99999999-9999-4999-8999-999999999999',
                      taxi,
                      123456,
                      6,
                      61,
                    ),
                    quote(
                      'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',
                      economy,
                      490,
                      4,
                      45,
                    ),
                  ],
                ).toJson(),
              );
            default:
              throw StateError('Unexpected request: ${r.url.path}');
          }
        }),
      );
      pickupController = ConfirmedPickupController(deps.api, deps.auth);
      addTearDown(deps.dispose);
      addTearDown(pickupController.dispose);
      await tester.pumpWidget(
        NuqlaRuntimeApp(
          role: 'rider',
          screens: nuqlaScreens,
          start: 1,
          home: 2,
          dependencies: deps,
        ),
      );
      await tester.pumpAndSettle();
      await tapKey(tester, 'rider-02-fig-19:1982');
      await tester.enterText(
        find.byKey(const ValueKey('design-field-query')),
        'صنعاء',
      );
      await tapKey(tester, 'design-search-submit');
      // A selected pin and a resolved address are not confirmation.
      pickupController.select(selectedPin);
      await tester.runAsync(pickupController.resolveSelected);
      await tester.pumpAndSettle();
      final canonical = pickupController.candidate!;
      expect(canonical.point.toJson(), pickup.point.toJson());
      expect(canonical.point.toJson(), isNot(selectedPin.toJson()));
      await tapKey(tester, 'rider-29-fig-19:2046');
      expect(fareCalls, 0);
      expect(find.byKey(const ValueKey('screen-29')), findsOneWidget);
      expect(pickupController.confirm(canonical), isTrue);
      await tapKey(tester, 'rider-29-fig-19:2046');
      expect(find.byKey(const ValueKey('screen-42')), findsOneWidget);
      expect(fareCalls, 1);
      expect(find.text('لا توجد سيارات متاحة'), findsNWidgets(2));
      await tapKey(tester, 'rider-42-fig-32:2566');
      expect(find.byKey(const ValueKey('screen-42')), findsOneWidget);
      expect(fareCalls, 2);
      expect(find.text('لا توجد سيارات متاحة'), findsNothing);
      expect(find.text('تعذر جلب العروض'), findsNWidgets(2));
      await tapKey(tester, 'rider-42-fig-32:2566');
      expect(find.byKey(const ValueKey('screen-4')), findsOneWidget);
      expect(fareCalls, 3);
      expect(pickupCalls, 4);
      expect(reverseCalls, 1);
      expect(find.text('YER 4.90'), findsOneWidget);
      expect(find.text('YER 1234.56'), findsOneWidget);
      expect(find.text('2 – 3 دقائق • 6 ركاب'), findsOneWidget);
      expect(find.text('نقطة الانطلاق المؤكدة'), findsOneWidget);
      expect(find.text('YER 800'), findsNothing);
      expect(find.text('YER 1500'), findsNothing);
      expect(find.text('الدفع غير متاح'), findsOneWidget);
      await tapKey(tester, 'rider-04-fig-19:2054');
      expect(find.byKey(const ValueKey('screen-4')), findsOneWidget);
      await tapKey(tester, 'rider-04-fig-19:2052');
      expect(find.byKey(const ValueKey('screen-5')), findsOneWidget);
      await tapKey(tester, 'rider-05-fig-19:2066');
      expect(find.byKey(const ValueKey('screen-32')), findsNothing);
      expect(requests.where((r) => r.url.path.contains('bookings')), isEmpty);
      expect(fareCalls, 3);
      expect(tester.takeException(), isNull);
      await tester.pumpWidget(const SizedBox());
    },
  );
}
