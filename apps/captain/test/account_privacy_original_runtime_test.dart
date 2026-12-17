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
  testWidgets('original 20 prepares a deletion request for support and 45 offers the phone change', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final sent = <http.Request>[];
    for (final home in [20, 45]) {
      final deps = AppDependencies(role: 'captain', enableAccountPrivacy: true, enableSupport: true, documentImages: ({required bool camera}) async => null,
        baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session(),
        transport: MockClient((r) async {
          if (r.method != 'GET') sent.add(r);
          if (r.url.path == '/api/v1/me') {
            return jsonResponse(Profile(id: session().actorId, fullName: 'كابتن حقيقي', phone: '+967770000002', status: 'active', version: 2).toJson());
          }
          return http.Response('', 503);
        }));
      await tester.pumpWidget(NuqlaRuntimeApp(key: ValueKey(home), role: 'captain', screens: nuqlaScreens, start: 44, home: home, dependencies: deps));
      await until(tester, find.byKey(ValueKey('screen-$home')));
      if (home == 20) {
        await tapKey(tester, 'privacy-data');
        await until(tester, find.byKey(const ValueKey('change-request')));
        await tester.tap(find.byKey(const ValueKey('change-request')));
        await until(tester, find.byKey(const ValueKey('screen-27')));
        expect(find.text('أطلب حذف حسابي وبياناتي'), findsOneWidget);
        expect(find.text('مشكلة في الحساب'), findsOneWidget);
      } else {
        await until(tester, find.text('+967770000002'));
        await tapKey(tester, 'privacy-phone');
        await until(tester, find.text('رقم الهاتف الجديد'));
      }
      await tester.pumpWidget(const SizedBox()); await tester.pumpAndSettle();
      deps.dispose();
    }
    expect(sent, isEmpty);
  });
}
