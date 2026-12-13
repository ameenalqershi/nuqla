import fs from 'node:fs';
const schemas=Object.keys(JSON.parse(fs.readFileSync('docs/contracts/openapi.v1.json')).components.schemas);
const code=`// Generated from OpenAPI; shared fixture cases are used by .NET too.
import 'dart:convert';
import 'dart:io';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:test/test.dart';
Map<String,dynamic> roundTrip(String name, Map<String,dynamic> value) => switch(name) {
`+schemas.map(n=>`  '${n}' => ${n}.fromJson(value).toJson(),`).join('\n')+`
  _ => throw ArgumentError(name),
};
void main() {
  final cases = jsonDecode(File('../../docs/contracts/fixtures/wire.json').readAsStringSync()) as List<dynamic>;
  for (final item in cases) {
    final c = item as Map<String,dynamic>;
    test('\${c['name']} \${c['variant']} wire round trip', () {
      final input = c['value'] as Map<String,dynamic>;
      expect(roundTrip(c['name'] as String, input), input);
    });
  }
  final invalid = jsonDecode(File('../../docs/contracts/fixtures/invalid-wire.json').readAsStringSync()) as List<dynamic>;
  for (final item in invalid) {
    final c = item as Map<String,dynamic>;
    test('reject \${c['name']} \${c['variant']}', () {
      expect(() => roundTrip(c['name'] as String,c['value'] as Map<String,dynamic>), throwsFormatException);
    });
  }
}
`;
fs.writeFileSync('packages/nuqla_api_client/test/wire_fixture_test.dart',code);
