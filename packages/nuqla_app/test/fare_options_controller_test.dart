import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/pricing/application/fare_options_controller.dart';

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
FareOptionsController controller(MockClient transport, DateTime Function() now) =>
  FareOptionsController(NuqlaClient(baseUri: Uri.parse('https://api.test'),
    accessToken: () async => 'test-access-token', transport: transport), now: now);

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
}
