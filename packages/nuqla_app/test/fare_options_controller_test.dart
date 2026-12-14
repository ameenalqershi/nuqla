import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/pricing/application/fare_options_controller.dart';
import 'package:nuqla_app/src/pricing/presentation/rider_fare_slots.dart';
import 'package:nuqla_app/src/authentication/application/auth_controller.dart';
import 'package:nuqla_app/src/authentication/domain/session_repository.dart';
import 'package:nuqla_app/src/authentication/data/api_session_repository.dart';
import 'package:nuqla_app/src/authentication/domain/session_vault.dart';

const pickup = Address(id: '11111111-1111-4111-8111-111111111111',
    label: 'Pickup', formattedAddress: 'Pickup', point: GeoPoint(latitude: 15, longitude: 44));
const destination = Address(id: '22222222-2222-4222-8222-222222222222',
    label: 'Destination', formattedAddress: 'Destination', point: GeoPoint(latitude: 15.1, longitude: 44.1));
const category = '33333333-3333-4333-8333-333333333333';
const quoteId = '44444444-4444-4444-8444-444444444444';
const request = FareRequest(pickup: pickup, destination: destination);
final initial = DateTime.utc(2026, 12, 13);
FareQuote quote({DateTime? expiry, bool available = true, String currency = 'YER'}) => FareQuote(
  id: quoteId, categoryId: category, categoryName: 'Economy', seats: 4,
  amount: Money(minorUnits: 490, currency: currency), distanceMeters: 1500,
  durationSeconds: 90, pickupEtaMinSeconds: 45, pickupEtaMaxSeconds: 60,
  available: available, expiresAt: expiry ?? initial.add(const Duration(minutes: 5)),
  tariffVersion: 1,
);
http.Response response(List<FareQuote> quotes) => http.Response(
  jsonEncode(FareOptions(quotes: quotes).toJson()), 200,
);
FareOptionsController controller(MockClient transport, DateTime Function() now, {AuthController? auth}) =>
  FareOptionsController(NuqlaClient(baseUri: Uri.parse('https://api.test'),
    accessToken: () async => 'test-access-token', transport: transport), now: now, auth: auth);

void main() {
  test('real generated transport, explicit selection, expiry and reset', () async {
    var now = initial;
    final c = controller(MockClient((r) async {
      expect(r.method, 'POST');
      expect(r.url.path, '/api/v1/fare-quotes/options');
      expect(r.headers['authorization'], 'Bearer test-access-token');
      expect(jsonDecode(r.body), request.toJson());
      return response([quote()]);
    }), () => now);
    addTearDown(c.dispose);
    await c.load(request);
    expect(c.quotes.single.amount.minorUnits, 490);
    expect(c.selected, isNull);
    expect(c.select(quoteId), isTrue);
    expect(c.selected!.id, quoteId);
    now = initial.add(const Duration(minutes: 5));
    expect(c.selected, isNull);
    expect(c.empty, isTrue);
    expect(c.select(quoteId), isFalse);
    c.reset();
    expect(c.loaded, isFalse);
    expect(c.quotes, isEmpty);
  });

  test('late responses and reset never restore a previous route or session', () async {
    final pending = <Completer<http.Response>>[];
    final c = controller(MockClient((_) {
      final completion = Completer<http.Response>();
      pending.add(completion);
      return completion.future;
    }), () => initial);
    addTearDown(c.dispose);
    final first = c.load(request);
    await Future<void>.delayed(Duration.zero);
    final second = c.load(const FareRequest(pickup: destination, destination: pickup));
    await Future<void>.delayed(Duration.zero);
    pending[1].complete(response([]));
    await second;
    pending[0].complete(response([quote()]));
    await first;
    expect(c.empty, isTrue);
    final third = c.load(request);
    await Future<void>.delayed(Duration.zero);
    c.reset();
    pending[2].complete(response([quote()]));
    await third;
    expect(c.loaded, isFalse);
    expect(c.quotes, isEmpty);
    expect(c.busy, isFalse);
  });

  test('unavailable and expired quotes cannot be selected; error clears old fare; retry loads fresh', () async {
    var calls = 0;
    final c = controller(MockClient((_) async {
      calls++;
      if (calls == 1) return response([quote(available: false)]);
      if (calls == 2) return response([quote(expiry: initial)]);
      if (calls == 3) return http.Response('unavailable', 503);
      return response([quote()]);
    }), () => initial);
    addTearDown(c.dispose);
    await c.load(request);
    expect(c.empty, isTrue);
    await c.retry();
    expect(c.empty, isTrue);
    await c.retry();
    expect(c.error, isNotNull);
    expect(c.empty, isFalse);
    expect(c.selected, isNull);
    await c.retry();
    expect(c.error, isNull);
    expect(c.select(quoteId), isTrue);
    expect(calls, 4);
  });

  test('duplicate category or quote IDs fail closed', () async {
    final c = controller(MockClient((_) async => response([quote(), quote()])), () => initial);
    addTearDown(c.dispose);
    await c.load(request);
    expect(c.error, isNotNull);
    expect(c.quotes, isEmpty);
    expect(c.select(quoteId), isFalse);
  });

  test('bound auth denies before login and clears at logout start', () async {
    final repository = FareTestSessions();
    final auth = AuthController(repository);
    final logout = Completer<void>();
    repository.pendingLogout = logout;
    var calls = 0;
    final c = controller(MockClient((_) async {
      calls++;
      return response([quote()]);
    }), () => initial, auth: auth);
    addTearDown(() async {
      c.dispose(); auth.dispose(); await repository.events.close();
    });
    await c.load(request);
    expect(calls, 0);
    repository.events.add(fareSession('first'));
    await Future<void>.delayed(Duration.zero);
    await c.load(request);
    expect(c.select(quoteId), isTrue);
    final signOut = auth.logout();
    expect(c.quotes, isEmpty);
    expect(c.selected, isNull);
    await c.load(request);
    expect(calls, 1);
    logout.complete();
    await signOut;
    expect(c.loaded, isFalse);
  });

  test('token rotation invalidates in-flight fare and retry payload', () async {
    final repository = FareTestSessions();
    final auth = AuthController(repository);
    final pending = Completer<http.Response>();
    var calls = 0;
    final c = controller(MockClient((_) {
      calls++;
      return pending.future;
    }), () => initial, auth: auth);
    addTearDown(() async {
      c.dispose(); auth.dispose(); await repository.events.close();
    });
    repository.events.add(fareSession('first'));
    await Future<void>.delayed(Duration.zero);
    final load = c.load(request);
    await Future<void>.delayed(Duration.zero);
    repository.events.add(fareSession('rotated'));
    await Future<void>.delayed(Duration.zero);
    pending.complete(response([quote()]));
    await load;
    await c.retry();
    expect(calls, 1);
    expect(c.quotes, isEmpty);
    expect(c.busy, isFalse);
    expect(c.loaded, isFalse);
  });

  test('expired fares never reappear after the wall clock moves backwards', () async {
    var clock = initial;
    final c = controller(MockClient((_) async => response([quote()])), () => clock);
    addTearDown(c.dispose);
    await c.load(request);
    expect(c.select(quoteId), isTrue);
    clock = initial.add(const Duration(minutes: 5));
    expect(c.selected, isNull);
    expect(c.quotes, isEmpty);
    clock = initial;
    expect(c.quotes, isEmpty);
    expect(c.select(quoteId), isFalse);
  });

  test('synchronous route reset cannot report successful selection', () async {
    final c = controller(MockClient((_) async => response([quote()])), () => initial);
    addTearDown(c.dispose);
    await c.load(request);
    c.addListener(() {
      if (c.selected != null) c.reset();
    });
    expect(c.select(quoteId), isFalse);
    expect(c.selected, isNull);
    expect(c.loaded, isFalse);
  });

  test('original R04/R05/R06 slots use approved IDs, not response order or fixture prices', () async {
    const taxi = '55555555-5555-4555-8555-555555555555';
    const family = '66666666-6666-4666-8666-666666666666';
    const taxiQuoteId = '77777777-7777-4777-8777-777777777777';
    final taxiQuote = FareQuote(
      id: taxiQuoteId, categoryId: taxi, categoryName: 'Server taxi', seats: 6,
      amount: const Money(minorUnits: 123456, currency: 'YER'),
      distanceMeters: 1500, durationSeconds: 90,
      pickupEtaMinSeconds: 61, pickupEtaMaxSeconds: 121,
      available: true, expiresAt: initial.add(const Duration(minutes: 5)),
      tariffVersion: 2,
    );
    final c = controller(MockClient((_) async => response([taxiQuote, quote()])), () => initial);
    addTearDown(c.dispose);
    final slots = RiderFareSlots(c, economyCategoryId: category,
      taxiCategoryId: taxi, familyCategoryId: family);
    expect(slots.priceText(4), '—');
    await c.load(request);
    expect(slots.firstAvailableScreen, 4);
    expect(slots.priceText(4), 'YER 4.90');
    expect(slots.priceText(5), 'YER 1234.56');
    expect(slots.etaText(5), '2 – 3 دقائق • 6 ركاب');
    expect(slots.priceText(6), '—');
    expect(slots.selectScreen(6), isFalse);
    expect(slots.selectScreen(5), isTrue);
    expect(c.selected?.id, taxiQuoteId);
    expect(slots.showNoVehicles, isFalse);
    expect(slots.hasUnmappedOptions, isFalse);
    c.reset();
    expect(slots.firstAvailableScreen, isNull);
    expect(slots.priceText(5), '—');
  });

  test('unmapped category is not an empty result and duplicate catalog mappings are rejected', () async {
    const other1 = '55555555-5555-4555-8555-555555555555';
    const other2 = '66666666-6666-4666-8666-666666666666';
    const other3 = '77777777-7777-4777-8777-777777777777';
    var calls = 0;
    final c = controller(MockClient((_) async => response(++calls == 1 ? [quote()] : [])), () => initial);
    addTearDown(c.dispose);
    expect(() => RiderFareSlots(c, economyCategoryId: other1,
      taxiCategoryId: other1, familyCategoryId: other3), throwsArgumentError);
    final slots = RiderFareSlots(c, economyCategoryId: other1,
      taxiCategoryId: other2, familyCategoryId: other3);
    await c.load(request);
    expect(slots.hasUnmappedOptions, isTrue);
    expect(slots.firstAvailableScreen, isNull);
    expect(slots.showNoVehicles, isFalse);
    await c.retry();
    expect(slots.showNoVehicles, isTrue);
    expect(slots.hasUnmappedOptions, isFalse);
  });

  test('actual repository restore, refresh and logout invalidate private fare state', () async {
    var clock = initial;
    Session session(String token) => Session(
      accessToken: token, refreshToken: 'refresh-$token',
      expiresAt: clock.add(const Duration(minutes: 15)),
      actorId: pickup.id, role: 'rider', permissions: [],
    );
    final vault = FareTestVault(session('original-access-token'));
    final logoutStarted = Completer<void>();
    final logoutReply = Completer<http.Response>();
    var fareCalls = 0;
    var refreshCalls = 0;
    final repository = ApiSessionRepository(
      baseUri: Uri.parse('https://api.test'), role: 'rider',
      vault: vault, now: () => clock,
      transport: MockClient((r) async {
        if (r.url.path == '/api/v1/auth/refresh') {
          refreshCalls++;
          expect(jsonDecode(r.body)['refreshToken'], 'refresh-original-access-token');
          return http.Response(jsonEncode(session('rotated-access-token').toJson()), 200);
        }
        if (r.url.path == '/api/v1/auth/logout') {
          expect(r.headers['authorization'], 'Bearer rotated-access-token');
          logoutStarted.complete();
          return logoutReply.future;
        }
        expect(r.url.path, '/api/v1/fare-quotes/options');
        expect(r.method, 'POST');
        fareCalls++;
        expect(r.headers['authorization'], fareCalls == 1
            ? 'Bearer original-access-token' : 'Bearer rotated-access-token');
        expect(jsonDecode(r.body), request.toJson());
        return response([quote(expiry: clock.add(const Duration(minutes: 5)))]);
      }),
    );
    final auth = AuthController(repository);
    final c = FareOptionsController(repository.api, auth: auth, now: () => clock);
    addTearDown(() { c.dispose(); auth.dispose(); repository.dispose(); });
    await c.load(request);
    expect(fareCalls, 0);
    // Valid restore may not emit repository.changes; AuthController carries
    // the restored value into its own notifier.
    await auth.restore();
    await c.load(request);
    expect(c.select(quoteId), isTrue);
    clock = initial.add(const Duration(minutes: 16));
    // Refresh during a fare request invalidates that generation, even
    // though the returned HTTP result belongs to the newly refreshed token.
    await c.load(request);
    await Future<void>.delayed(Duration.zero);
    expect(refreshCalls, 1);
    expect(fareCalls, 2);
    expect(c.quotes, isEmpty);
    expect(c.loaded, isFalse);
    await c.retry();
    expect(fareCalls, 2);
    await c.load(request);
    expect(c.select(quoteId), isTrue);
    final signingOut = auth.logout();
    expect(c.selected, isNull);
    expect(c.quotes, isEmpty);
    await logoutStarted.future;
    await c.load(request);
    expect(fareCalls, 3);
    logoutReply.complete(http.Response('', 204));
    await signingOut;
    expect(vault.value, isNull);
    expect(await repository.accessToken(), isNull);
    expect(c.loaded, isFalse);
  });

}


Session fareSession(String token) => Session(
  accessToken: token, refreshToken: 'refresh-$token',
  expiresAt: DateTime.utc(2030), actorId: pickup.id, role: 'rider', permissions: [],
);

final class FareTestSessions implements SessionRepository {
  final events = StreamController<Session?>.broadcast();
  Completer<void>? pendingLogout;
  @override
  Stream<Session?> get changes => events.stream;
  @override
  Future<void> logout() async {
    await pendingLogout?.future;
    events.add(null);
  }
  @override
  Future<Session?> restore() async => null;
  @override
  Future<String?> accessToken() async => null;
  @override
  Future<OtpChallenge> requestOtp(String phone) => throw UnimplementedError();
  @override
  Future<Session> verifyOtp(String challengeId, String code) => throw UnimplementedError();
  @override
  Future<Session> adminLogin(String email, String password, String otpCode) => throw UnimplementedError();
}


final class FareTestVault implements SessionVault {
  FareTestVault(this.value);
  Session? value;
  @override
  Future<Session?> read() async => value;
  @override
  Future<void> write(Session session) async { value = session; }
  @override
  Future<void> clear() async { value = null; }
}
