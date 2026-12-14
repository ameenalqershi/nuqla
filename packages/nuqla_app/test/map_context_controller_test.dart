import 'dart:async';
import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/authentication/application/auth_controller.dart';
import 'package:nuqla_app/src/authentication/domain/session_repository.dart';
import 'package:nuqla_app/src/geography/application/map_context_controller.dart';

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

void main() {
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
