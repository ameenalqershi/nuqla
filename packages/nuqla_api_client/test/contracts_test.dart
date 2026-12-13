import 'dart:convert';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:test/test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

void main() {
  test('Money uses exact integer minor units and round-trips', () {
    const money = Money(minorUnits: 1234567890123, currency: 'YER');
    expect(Money.fromJson(jsonDecode(jsonEncode(money.toJson()))).minorUnits, 1234567890123);
  });
  test('Client sends authenticated versioned request with idempotency', () async {
    final transport = MockClient((r) async {
      expect(r.method, 'POST');
      expect(r.url.path, '/api/v1/wallet/transfers');
      expect(r.headers['Authorization'], 'Bearer test-token');
      expect(r.headers['Idempotency-Key'], 'unique-key-123456789');
      expect(jsonDecode(r.body)['amount']['minorUnits'], 1000);
      return http.Response(jsonEncode({'id':'00000000-0000-0000-0000-000000000001','amount':{'minorUnits':1000,'currency':'YER'},'status':'completed','createdAt':'2026-12-13T00:00:00Z'}), 200);
    });
    final client = NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'test-token');
    final receipt = await client.transferFunds(body: const TransferRequest(quoteId: '12345678-1234-4234-8234-123456789abc', recipientPhone: '+967700000000', amount: Money(minorUnits: 1000, currency: 'YER')), idempotencyKey: 'unique-key-123456789');
    expect(receipt.amount.minorUnits, 1000);
  });
  test('Health uses anonymous versioned route', () async {
    final client = NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: MockClient((r) async {
      expect(r.url.path, '/api/v1/health');
      expect(r.headers.containsKey('Authorization'), false);
      return http.Response('{"status":"ok"}', 200);
    }));
    expect((await client.health()).status, 'ok');
  });
}
