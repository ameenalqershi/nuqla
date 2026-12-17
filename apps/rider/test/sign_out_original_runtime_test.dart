import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'account_privacy_original_runtime_test.dart' show until;
import 'original_runtime_test.dart' show MemoryVault, session, jsonResponse, tapKey;
import 'support_original_runtime_test.dart' show screen;

void main() {
  testWidgets('the sign-out row of original 10 asks first, then ends the session', (tester) async {
    final vault = MemoryVault()..value = session(), ended = <String>[];
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'rider', baseUri: Uri.parse('https://api.test'), vault: vault, transport: MockClient((r) async {
      if (r.method == 'POST') ended.add(r.url.path);
      if (r.url.path == '/api/v1/me') {
        return jsonResponse(Profile(id: session().actorId, fullName: 'راكب حقيقي', phone: '+967770000001', status: 'active', version: 4).toJson());
      }
      return r.url.path == '/api/v1/auth/logout' ? http.Response('', 204) : http.Response('', 503);
    }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'rider', screens: nuqlaScreens, start: 1, home: 10, dependencies: deps));
    await until(tester, screen(10));

    await tapKey(tester, 'design-logout'); await until(tester, find.text('تسجيل الخروج؟'));
    await tester.tap(find.text('إلغاء')); await tester.pumpAndSettle();
    expect(ended, isEmpty);
    expect(deps.auth.session, isNotNull);

    await tapKey(tester, 'design-logout'); await until(tester, find.text('تسجيل الخروج؟'));
    await tester.tap(find.widgetWithText(TextButton, 'تسجيل الخروج')); await until(tester, screen(1));
    expect(ended, ['/api/v1/auth/logout']);
    expect(vault.value, isNull);
  });
}
