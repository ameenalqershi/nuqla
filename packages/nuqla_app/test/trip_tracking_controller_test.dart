import 'dart:async';
import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/geography/application/trip_tracking_controller.dart';

const a = '12345678-1234-4234-8234-123456789ab1';
const b = '12345678-1234-4234-8234-123456789ab2';

http.Response gps(int sequence) => http.Response(jsonEncode({
  'point': {'latitude': 15.3, 'longitude': 44.2},
  'recordedAt': '2026-12-13T04:00:00Z',
  'accuracyMeters': 10,
  'sequence': sequence,
}), 200);

http.Response route(String id) => http.Response(jsonEncode({
  'tripId': id,
  'route': {
    'points': [
      {'latitude': 15.3, 'longitude': 44.2},
      {'latitude': 15.4, 'longitude': 44.3},
    ],
    'distanceMeters': 1500,
    'durationSeconds': 90,
    'calculatedAt': '2026-12-13T04:00:00Z',
  },
  'remainingDistanceMeters': 1500,
  'remainingSeconds': 90,
  'version': 1,
}), 200);

TripTrackingController controllerFor(
  Future<http.Response> Function(http.Request) handler,
) => TripTrackingController(NuqlaClient(
  baseUri: Uri.parse('https://api.test'),
  accessToken: () async => 'test-token',
  transport: MockClient(handler),
));

bool isLocation(http.Request request) => request.url.path.endsWith('/location');

void main() {
  test('uses exact trip endpoints and publishes server route and location', () async {
    final paths = <String>[];
    final controller = controllerFor((request) async {
      paths.add(request.url.path);
      return isLocation(request) ? gps(1) : route(a);
    });
    addTearDown(controller.dispose);
    await controller.load(a);
    expect(paths, unorderedEquals(['/api/v1/trips/$a/location', '/api/v1/trips/$a/route']));
    expect(controller.tripId, a);
    expect(controller.location?.sequence, 1);
    expect(controller.route?.remainingDistanceMeters, 1500);
    expect(controller.busy, isFalse);
    expect(controller.error, isNull);
  });

  test('old trip completion cannot replace selected trip', () async {
    final pending = <String, Completer<http.Response>>{};
    final controller = controllerFor((request) =>
      (pending[request.url.path] = Completer<http.Response>()).future);
    addTearDown(controller.dispose);
    final old = controller.load(a);
    await Future<void>.delayed(Duration.zero);
    final current = controller.load(b);
    await Future<void>.delayed(Duration.zero);
    pending['/api/v1/trips/$b/location']!.complete(gps(2));
    pending['/api/v1/trips/$b/route']!.complete(route(b));
    await current;
    pending['/api/v1/trips/$a/location']!.complete(gps(1));
    pending['/api/v1/trips/$a/route']!.complete(route(a));
    await old;
    expect(controller.tripId, b);
    expect(controller.route?.tripId, b);
    expect(controller.location?.sequence, 2);
  });

  test('clear invalidates pending location and route', () async {
    final pending = <String, Completer<http.Response>>{};
    final controller = controllerFor((request) =>
      (pending[request.url.path] = Completer<http.Response>()).future);
    addTearDown(controller.dispose);
    final read = controller.load(a);
    await Future<void>.delayed(Duration.zero);
    controller.clear();
    pending['/api/v1/trips/$a/location']!.complete(gps(1));
    pending['/api/v1/trips/$a/route']!.complete(route(a));
    await read;
    expect(controller.tripId, isNull);
    expect(controller.location, isNull);
    expect(controller.route, isNull);
    expect(controller.busy, isFalse);
  });

  for (final status in [401, 403, 404, 409, 503]) {
    test('failed refresh ($status) removes both prior results', () async {
      var allowed = true;
      final controller = controllerFor((request) async {
        if (isLocation(request)) return gps(1);
        return allowed ? route(a) : http.Response(
          jsonEncode({'title': 'Unavailable', 'status': status}), status,
        );
      });
      addTearDown(controller.dispose);
      await controller.load(a);
      expect(controller.location, isNotNull);
      allowed = false;
      await controller.refresh();
      expect(controller.location, isNull);
      expect(controller.route, isNull);
      expect(controller.error, isNotNull);
      expect(controller.busy, isFalse);
    });
  }

  test('mismatched route trip is rejected', () async {
    final controller = controllerFor((request) async =>
      isLocation(request) ? gps(1) : route(b));
    addTearDown(controller.dispose);
    await controller.load(a);
    expect(controller.location, isNull);
    expect(controller.route, isNull);
    expect(controller.error, isNotNull);
  });

  test('disposed controller ignores outstanding results', () async {
    final pending = <String, Completer<http.Response>>{};
    final controller = controllerFor((request) =>
      (pending[request.url.path] = Completer<http.Response>()).future);
    final read = controller.load(a);
    await Future<void>.delayed(Duration.zero);
    controller.dispose();
    pending['/api/v1/trips/$a/location']!.complete(gps(1));
    pending['/api/v1/trips/$a/route']!.complete(route(a));
    await read;
    expect(controller.location, isNull);
    expect(controller.route, isNull);
  });
}
