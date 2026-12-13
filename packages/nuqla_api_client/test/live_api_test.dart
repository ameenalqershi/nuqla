import 'dart:convert';
import 'dart:io';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:test/test.dart';

void main() {
  final uri = Platform.environment['NUQLA_TEST_API_URI'];
  test('Dart client reads real ASP.NET Core health response', () async {
    final transport = http.Client();
    addTearDown(transport.close);
    final client = NuqlaClient(baseUri: Uri.parse(uri!), transport: transport);
    expect((await client.health()).status, 'ok');
  }, skip: uri == null ? 'Start the real backend and set NUQLA_TEST_API_URI' : false);
  test('Real ASP.NET Core unknown route returns typed Problem', () async {
    final transport = http.Client();
    addTearDown(transport.close);
    final response = await transport.get(Uri.parse(uri!).resolve('/api/v1/not-implemented'), headers: {'Accept':'application/problem+json'});
    expect(response.statusCode, 404);
    expect(response.headers['content-type'], startsWith('application/problem+json'));
    final problem = Problem.fromJson(response.bodyBytes.isEmpty ? {} : jsonDecode(response.body) as Map<String, dynamic>);
    expect(problem.status, 404);
    expect(problem.code, 'http_404');
    expect(problem.traceId, isNotEmpty);
  }, skip: uri == null ? 'Start the real backend and set NUQLA_TEST_API_URI' : false);
}
