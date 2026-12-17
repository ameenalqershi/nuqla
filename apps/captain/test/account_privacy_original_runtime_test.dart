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
  testWidgets('original 20 deletes the account with a code once nothing is owed, and 45 offers the phone change', (tester) async {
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
          if (r.url.path == '/api/v1/me/deletion/challenge') {
            if (sent.length == 1) {
              return http.Response(jsonEncode(const Problem(typeValue: 'https://nuqla.test/p', title: 'لديك عمولات لم تُسوَّ بعد', status: 409, code: 'state_conflict', traceId: 't').toJson()), 409,
                  headers: {'content-type': 'application/problem+json; charset=utf-8'});
            }
            final now = DateTime.now().toUtc();
            return jsonResponse(OtpChallenge(challengeId: 'a0000000-1111-4111-8111-111111111111', expiresAt: now.add(const Duration(minutes: 5)), resendAfter: now.add(const Duration(minutes: 1))).toJson());
          }
          if (r.url.path == '/api/v1/me/deletion') {
            return jsonResponse(DeletionReceipt(requestId: 'b0000000-1111-4111-8111-111111111111', status: 'requested', requestedAt: DateTime.now().toUtc()).toJson());
          }
          return http.Response('', 503);
        }));
      await tester.pumpWidget(NuqlaRuntimeApp(key: ValueKey(home), role: 'captain', screens: nuqlaScreens, start: 44, home: home, dependencies: deps));
      await until(tester, find.byKey(ValueKey('screen-$home')));
      if (home == 20) {
        await tapKey(tester, 'privacy-data');
        await until(tester, find.byKey(const ValueKey('change-request')));
        Future<void> ask() async {
          await tester.tap(find.byKey(const ValueKey('change-request')));
          await until(tester, find.text('لم أعد أستخدم التطبيق')); await tester.pumpAndSettle();
          await tester.tap(find.text('الخصوصية').last);
        }
        await ask();
        // The server decides whether money is still open.
        await until(tester, find.text('لديك عمولات لم تُسوَّ بعد'));
        expect(sent.single.url.path, '/api/v1/me/deletion/challenge');
        expect(find.byKey(const ValueKey('change-value')), findsNothing);
        await tapKey(tester, 'privacy-data');
        await until(tester, find.byKey(const ValueKey('change-request')));
        await ask();
        await until(tester, find.byKey(const ValueKey('change-value')));
        await tester.enterText(find.byKey(const ValueKey('change-value')), '123456');
        await tester.tap(find.byKey(const ValueKey('change-next')));
        await until(tester, find.text('استلمنا طلب الحذف'));
        final body = jsonDecode(sent.last.body) as Map;
        expect((sent.last.url.path, body['code'], body['reasonCode']), ('/api/v1/me/deletion', '123456', 'privacy'));
        await tester.tap(find.text('حسنًا'));
        await until(tester, find.byKey(const ValueKey('screen-44')));
        sent.clear();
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
