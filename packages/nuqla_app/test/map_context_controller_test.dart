import 'dart:async';
import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/authentication/application/auth_controller.dart';
import 'package:nuqla_app/src/authentication/domain/session_repository.dart';
import 'package:nuqla_app/src/geography/application/map_context_controller.dart';
import 'package:nuqla_app/src/geography/application/confirmed_pickup_controller.dart';
import 'package:nuqla_app/src/pricing/application/fare_options_controller.dart';

const first = GeoPoint(latitude: 15.3, longitude: 44.2);
const second = GeoPoint(latitude: 12.8, longitude: 45.0);
const cityId = '12345678-1234-4234-8234-123456789ab1';

http.Response contextResponse(GeoPoint point, {String city = 'صنعاء'}) =>
    http.Response.bytes(utf8.encode(jsonEncode({
      'cityId': cityId,
      'cityName': city,
      'point': point.toJson(),
    })), 200, headers: {'content-type': 'application/json; charset=utf-8'});

Session session(String token, {String role = 'rider', List<String> permissions = const []}) =>
    Session(accessToken: token, refreshToken: 'refresh-$token',
        expiresAt: DateTime.utc(2030), actorId: cityId, role: role,
        permissions: permissions);

final class Sessions implements SessionRepository {
  final events = StreamController<Session?>.broadcast();
  Completer<void>? logoutGate;
  @override
  Stream<Session?> get changes => events.stream;
  @override
  Future<void> logout() async {
    await logoutGate?.future;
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

final class Fixture {
  Fixture(Future<http.Response> Function(http.Request) handler, {Session? initial}) {
    auth = AuthController(repository)..session = initial;
    controller = MapContextController(NuqlaClient(
      baseUri: Uri.parse('https://api.test'),
      accessToken: () async => auth.session?.accessToken,
      transport: MockClient(handler),
    ), auth);
    addTearDown(() async {
      controller.dispose();
      auth.dispose();
      await repository.events.close();
    });
  }
  final repository = Sessions();
  late final AuthController auth;
  late final MapContextController controller;

  Future<void> change(Session? value) async {
    repository.events.add(value);
    await Future<void>.delayed(Duration.zero);
  }
}

http.Response pickupResponse(GeoPoint point) => http.Response.bytes(
    utf8.encode(jsonEncode({
      'id': cityId,
      'label': 'عنوان الانطلاق',
      'formattedAddress': 'شارع موثوق',
      'point': point.toJson(),
    })), 200, headers: {'content-type': 'application/json; charset=utf-8'});

void main() {
  test('confirmed pickup composes with the real fare controller and invalidates pending quote on draft change', () async {
    final live = session('initial');
    final now = DateTime.utc(2026,12,14);
    final quoteResponse = Completer<http.Response>();
    const destination = Address(id: '22222222-2222-4222-8222-222222222222',
      label: 'Destination', formattedAddress: 'Destination', point: first);
    var fareCalls = 0;
    final f = Fixture((request) async {
      if (request.url.path == '/api/v1/locations/reverse') {
        expect(jsonDecode(request.body), first.toJson());
        return pickupResponse(second);
      }
      expect(request.url.path, '/api/v1/fare-quotes/options');
      expect(request.method, 'POST');
      fareCalls++;
      final body = jsonDecode(request.body) as Map<String,dynamic>;
      expect(body['pickup'], {
        'id': cityId, 'label': 'عنوان الانطلاق',
        'formattedAddress': 'شارع موثوق', 'point': second.toJson(),
      });
      expect(body['destination'], destination.toJson());
      return quoteResponse.future;
    }, initial: live);
    final pickup = ConfirmedPickupController(f.controller.api, f.auth);
    final fare = FareOptionsController(f.controller.api, auth: f.auth, now: () => now);
    // Explicit test host composition: real original runtime must install
    // equivalent invalidation at the serial handoff, not retain stale quotes.
    pickup.addListener(fare.reset);
    addTearDown(() {
      pickup.removeListener(fare.reset);
      fare.dispose();
      pickup.dispose();
    });
    Future<void> quote() async {
      final address = await pickup.confirmedPickup(live);
      if (address != null) {
        await fare.load(FareRequest(pickup: address, destination: destination));
      }
    }
    pickup.select(first);
    await pickup.resolveSelected();
    await quote();
    expect(fareCalls, 0);
    expect(pickup.confirm(pickup.candidate!), isTrue);
    final pending = quote();
    await Future<void>.delayed(Duration.zero);
    expect(fareCalls, 1);
    expect(fare.busy, isTrue);
    pickup.select(second);
    quoteResponse.complete(http.Response(jsonEncode(FareOptions(quotes: [
      FareQuote(id: '44444444-4444-4444-8444-444444444444',
        categoryId: '33333333-3333-4333-8333-333333333333',
        categoryName: 'Economy', seats: 4,
        amount: const Money(minorUnits: 490,currency: 'YER'),
        distanceMeters: 1500, durationSeconds: 90,
        pickupEtaMinSeconds: 45,pickupEtaMaxSeconds: 60,
        available: true,expiresAt: now.add(const Duration(minutes: 5)),tariffVersion: 1),
    ]).toJson()),200));
    await pending;
    expect(fare.busy, isFalse);
    expect(fare.loaded, isFalse);
    expect(fare.quotes,isEmpty);
    expect(fare.selected,isNull);
    await quote();
    expect(fareCalls,1);
  });

  test('pickup requires explicit confirmation of server canonical address and exact session', () async {
    var calls = 0;
    final live = session('initial');
    final f = Fixture((request) async {
      calls++;
      expect(request.method, 'POST');
      expect(request.url.path, '/api/v1/locations/reverse');
      expect(jsonDecode(request.body), first.toJson());
      return pickupResponse(second);
    }, initial: live);
    final pickup = ConfirmedPickupController(f.controller.api, f.auth);
    addTearDown(pickup.dispose);
    pickup.select(first);
    expect(calls, 0);
    await pickup.resolveSelected();
    expect(calls, 1);
    final candidate = pickup.candidate!;
    expect(candidate.point.toJson(), second.toJson());
    expect(candidate.label, 'عنوان الانطلاق');
    expect(await pickup.confirmedPickup(live), isNull);
    expect(pickup.confirm(Address.fromJson(candidate.toJson())), isFalse);
    expect(pickup.confirm(candidate), isTrue);
    expect(await pickup.confirmedPickup(live), same(candidate));
    expect(await pickup.confirmedPickup(session('initial')), isNull);
    pickup.select(second);
    expect(await pickup.confirmedPickup(live), isNull);
    expect(pickup.candidate, isNull);
  });

  test('pickup changed while lookup is pending cannot confirm stale address', () async {
    final live = session('initial');
    final pending = Completer<http.Response>();
    var calls = 0;
    final f = Fixture((_) {calls++; return pending.future;}, initial: live);
    final pickup = ConfirmedPickupController(f.controller.api, f.auth);
    addTearDown(pickup.dispose);
    pickup.select(first);
    final old = pickup.resolveSelected();
    await Future<void>.delayed(Duration.zero);
    pickup.select(second);
    pending.complete(pickupResponse(first));
    await old;
    expect(pickup.candidate, isNull);
    expect(await pickup.confirmedPickup(live), isNull);
    expect(calls, 1);
  });

  test('pickup confirmation clears on rotation, logout start and rejected provider response', () async {
    var calls = 0;
    final live = session('initial');
    final f = Fixture((_) async {
      calls++;
      if (calls == 2) return http.Response('{"title":"Unavailable","status":503}',503);
      return pickupResponse(first);
    }, initial: live);
    final pickup = ConfirmedPickupController(f.controller.api, f.auth);
    addTearDown(pickup.dispose);
    pickup.select(first);
    await pickup.resolveSelected();
    expect(pickup.confirm(pickup.candidate!), isTrue);
    await pickup.resolveSelected();
    expect(pickup.error, isNotNull);
    expect(await pickup.confirmedPickup(live), isNull);
    await pickup.resolveSelected();
    expect(pickup.confirm(pickup.candidate!), isTrue);
    final rotated = session('rotated');
    await f.change(rotated);
    expect(pickup.candidate, isNull);
    expect(await pickup.confirmedPickup(rotated), isNull);
    pickup.select(first);
    await pickup.resolveSelected();
    expect(pickup.confirm(pickup.candidate!), isTrue);
    f.repository.logoutGate = Completer<void>();
    final logout = f.auth.logout();
    expect(await pickup.confirmedPickup(rotated), isNull);
    expect(pickup.candidate, isNull);
    f.repository.logoutGate!.complete();
    await logout;
  });

  test('pickup does not dispatch for missing rider session or invalid pin', () async {
    var calls = 0;
    final f = Fixture((_) async {calls++; return pickupResponse(first);});
    final pickup = ConfirmedPickupController(f.controller.api, f.auth);
    addTearDown(pickup.dispose);
    pickup.select(first);
    await pickup.resolveSelected();
    await f.change(session('captain', role: 'captain'));
    pickup.select(first);
    await pickup.resolveSelected();
    await f.change(session('rider'));
    pickup.select(const GeoPoint(latitude: double.nan, longitude: 0));
    await pickup.resolveSelected();
    expect(calls, 0);
    expect(pickup.candidate, isNull);
  });


  test('restored rider session uses exact point and generated API without guessed fields', () async {
    final f = Fixture((request) async {
      expect(request.method, 'POST');
      expect(request.url.path, '/api/v1/locations/context');
      expect(jsonDecode(request.body), first.toJson());
      return contextResponse(first);
    }, initial: session('initial'));
    await f.controller.resolve(first);
    expect(f.controller.context?.cityName, 'صنعاء');
    expect(f.controller.context?.streetName, isNull);
    expect(f.controller.context?.districtName, isNull);
    expect(f.controller.error, isNull);
  });

  test('selection change invalidates pending lookup without new HTTP call', () async {
    var calls = 0;
    final pending = Completer<http.Response>();
    final f = Fixture((_) { calls++; return pending.future; },
        initial: session('initial'));
    final old = f.controller.resolve(first);
    await Future<void>.delayed(Duration.zero);
    f.controller.select(second);
    expect(f.controller.point?.latitude, second.latitude);
    expect(f.controller.busy, isFalse);
    pending.complete(contextResponse(first));
    await old;
    expect(f.controller.context, isNull);
    expect(calls, 1);
  });

  test('staff requires exact permission and missing session never dispatches', () async {
    var calls = 0;
    final f = Fixture((_) async {calls++; return contextResponse(first);});
    await f.controller.resolve(first);
    await f.change(session('staff', role: 'control', permissions: ['map-01.listZones']));
    await f.controller.resolve(first);
    expect(calls, 0);
    await f.change(session('allowed', role: 'control', permissions: ['map-01.getMapContext']));
    await f.controller.resolve(first);
    expect(calls, 1);
    expect(f.controller.context?.cityName, 'صنعاء');
    await f.change(session('revoked', role: 'control'));
    expect(f.controller.context, isNull);
    expect(f.controller.point, isNull);
  });

  test('response for a different point is rejected, as are invalid coordinates', () async {
    var calls = 0;
    final f = Fixture((_) async {calls++; return contextResponse(second);},
        initial: session('initial', role: 'captain'));
    await f.controller.resolve(const GeoPoint(latitude: 91, longitude: 0));
    expect(calls, 0);
    expect(f.controller.error, isNotNull);
    await f.controller.resolve(first);
    expect(calls, 1);
    expect(f.controller.context, isNull);
    expect(f.controller.error, isNotNull);
  });

  test('same actor rotation and logout clear location context', () async {
    final pending = Completer<http.Response>();
    var calls = 0;
    final f = Fixture((_) async {
      calls++;
      if (calls == 1) return pending.future;
      return contextResponse(first);
    }, initial: session('initial'));
    final old = f.controller.resolve(first);
    await Future<void>.delayed(Duration.zero);
    await f.change(session('rotated'));
    pending.complete(contextResponse(first));
    await old;
    expect(f.controller.context, isNull);
    await f.controller.resolve(first);
    expect(f.controller.context, isNotNull);
    f.repository.logoutGate = Completer<void>();
    final logout = f.auth.logout();
    expect(f.controller.context, isNull);
    await f.controller.resolve(first);
    expect(calls, 2);
    f.repository.logoutGate!.complete();
    await logout;
  });

  test('provider failure does not retain prior context or invent a city', () async {
    var calls = 0;
    final f = Fixture((_) async {
      calls++;
      if (calls == 1) return contextResponse(first);
      return http.Response('{"title":"Unavailable","status":503}',503);
    }, initial: session('initial'));
    await f.controller.resolve(first);
    expect(f.controller.context, isNotNull);
    await f.controller.refresh();
    expect(f.controller.context, isNull);
    expect(f.controller.error, isNotNull);
    expect(f.controller.busy, isFalse);
  });
}
