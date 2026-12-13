import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:test/test.dart';

void main() {
  late NuqlaClient client;
  setUp(() {
    client = NuqlaClient(baseUri: Uri.parse('https://example.invalid'), accessToken: () async => 'test-token',
      transport: MockClient((_) async => throw StateError('Invalid input must not reach transport')));
  });
  test('Rejects out of range pagination before transport', () async {
    await expectLater(client.listTrips(limit: 101), throwsFormatException);
    await expectLater(client.listTrips(limit: 0), throwsFormatException);
  });
  test('Rejects invalid resource identifiers and headers before transport', () async {
    await expectLater(client.getTrip(id:'bad-id'), throwsFormatException);
    await expectLater(client.transitionTrip(body: const TripAction(action:'cancel'), id:'12345678-1234-4234-8234-123456789abc', idempotencyKey:'short', ifMatch:'1'), throwsFormatException);
    await expectLater(client.transitionTrip(body: const TripAction(action:'cancel'), id:'12345678-1234-4234-8234-123456789abc', idempotencyKey:'unique-key-123456789', ifMatch:''), throwsFormatException);
  });
  test('Rejects invalid enum before transport', () async {
    await expectLater(client.transitionTrip(body: const TripAction(action:'unknown'), id:'12345678-1234-4234-8234-123456789abc', idempotencyKey:'unique-key-123456789', ifMatch:'1'), throwsFormatException);
  });
}
