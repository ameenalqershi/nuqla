import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/geography/application/location_search_controller.dart';
import 'package:nuqla_app/src/places/application/places_controller.dart';
import 'package:nuqla_app/src/places/data/api_places_repository.dart';

const addressId = '11111111-1111-4111-8111-111111111111';
const placeId = '22222222-2222-4222-8222-222222222222';
final address = Address(
  id: addressId,
  label: 'صنعاء',
  formattedAddress: 'شارع حدة، صنعاء',
  point: GeoPoint(latitude: 15.33, longitude: 44.2),
);
final saved = SavedPlace(
  id: placeId,
  kind: 'home',
  label: 'المنزل',
  address: address,
  version: 1,
);

void main() {
  test(
    'failed save reuses its request key and successful retry does not duplicate the place',
    () async {
      final keys = <String?>[];
      final api = NuqlaClient(
        baseUri: Uri.parse('https://api.test'),
        accessToken: () async => 'test-access-token',
        transport: MockClient((request) async {
          keys.add(request.headers['Idempotency-Key']);
          if (keys.length == 1) throw http.ClientException('response lost');
          return http.Response(
            jsonEncode(saved.toJson()),
            200,
            headers: {'content-type': 'application/json; charset=utf-8'},
          );
        }),
      );
      final controller = PlacesController(ApiPlacesRepository(api));
      addTearDown(controller.dispose);
      final input = SavePlace(label: 'المنزل', kind: 'home', address: address);
      expect(await controller.save(input), isFalse);
      expect(controller.error, contains('تحقق من الإنترنت'));
      expect(await controller.save(input), isTrue);
      expect(keys.first, isNotNull);
      expect(keys.first!.length, greaterThanOrEqualTo(16));
      expect(keys.first, keys.last);
      expect(controller.items.single.id, placeId);
    },
  );

  test('saved places search, save and delete use API responses', () async {
    final requests = <http.Request>[];
    final api = NuqlaClient(
      baseUri: Uri.parse('https://api.test'),
      accessToken: () async => 'test-access-token',
      transport: MockClient((request) async {
        requests.add(request);
        if (request.url.path == '/api/v1/locations/search') {
          expect(jsonDecode(request.body)['query'], 'صنعاء');
          return http.Response(
            jsonEncode(AddressPage(items: [address]).toJson()),
            200,
            headers: {'content-type': 'application/json; charset=utf-8'},
          );
        }
        if (request.method == 'GET') return http.Response('{"items":[]}', 200);
        if (request.method == 'POST') {
          expect(jsonDecode(request.body)['label'], 'المنزل');
          expect(request.headers['Idempotency-Key'], isNotEmpty);
          return http.Response(
            jsonEncode(saved.toJson()),
            200,
            headers: {'content-type': 'application/json; charset=utf-8'},
          );
        }
        expect(request.method, 'DELETE');
        expect(request.url.path, '/api/v1/me/places/$placeId');
        expect(request.headers['If-Match'], '1');
        return http.Response('', 204);
      }),
    );
    final controller = PlacesController(ApiPlacesRepository(api));
    final search = LocationSearchController(api);
    addTearDown(controller.dispose);
    addTearDown(search.dispose);
    await controller.load();
    expect(controller.items, isEmpty);
    await search.search('صنعاء');
    expect(search.items.single.formattedAddress, 'شارع حدة، صنعاء');
    expect(
      await controller.save(
        SavePlace(label: 'المنزل', kind: 'home', address: search.items.single),
      ),
      isTrue,
    );
    expect(controller.items.single.id, placeId);
    expect(requests.where((r) => r.method == 'DELETE'), isEmpty);
    expect(await controller.delete(controller.items.single), isTrue);
    expect(requests.where((r) => r.method == 'DELETE'), hasLength(1));
    expect(controller.items, isEmpty);
  });
}
