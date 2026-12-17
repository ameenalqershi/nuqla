import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, session, jsonResponse, tapKey;
import 'support_original_runtime_test.dart' show until;

void main() {
  testWidgets('original 18 reports an accident and never shares without a trip', (tester) async {
    final sent = <http.Request>[];
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'captain', enableSafety: true, enableSupport: true, documentImages: ({required bool camera}) async => null, openLink: (_) async => true,
      baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session(),
      transport: MockClient((r) async {
        if (r.url.path == '/api/v1/me') return http.Response('', 503);
        sent.add(r);
        return jsonResponse(Incident(id: '30000001-1111-4111-8111-111111111111', status: 'open', category: 'accident', createdAt: DateTime.utc(2026),
          version: 1, referenceNumber: 'S-8', updatedAt: DateTime.utc(2026)).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: 15, dependencies: deps));
    await until(tester, find.byKey(const ValueKey('screen-15')));
    await tapKey(tester, 'captain-15-fig-19:2150');
    await until(tester, find.byKey(const ValueKey('screen-18')));
    await tapKey(tester, 'safety-share');
    await until(tester, find.text('لا توجد رحلة جارية لمشاركتها'));
    await tapKey(tester, 'safety-accident');
    await until(tester, find.byKey(const ValueKey('change-value')));
    await tester.enterText(find.byKey(const ValueKey('change-value')), 'حادث بسيط في شارع الستين');
    expect(sent, isEmpty);
    await tester.tap(find.byKey(const ValueKey('change-next')));
    await tester.pump(const Duration(seconds: 5));
    await until(tester, find.textContaining('S-8'));
    expect(jsonDecode(sent.single.body), {'category': 'accident', 'description': 'حادث بسيط في شارع الستين'});
    await tester.pumpWidget(const SizedBox());
  });
}
