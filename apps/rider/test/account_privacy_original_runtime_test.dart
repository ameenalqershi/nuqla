import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, session, jsonResponse, tapKey;
import 'support_original_runtime_test.dart' show screen;

const challengeId = '40000001-1111-4111-8111-111111111111';

/// Lets requests finish and dialogs close; both need real and test time here.
Future<void> until(WidgetTester tester, Finder finder) async {
  for (var i = 0; i < 60; i++) {
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
    await tester.pump(const Duration(milliseconds: 100));
    if (finder.evaluate().length == 1 && !tester.binding.hasScheduledFrame) return;
  }
  expect(finder, findsOneWidget);
}

void main() {
  late List<http.Request> sent;
  late MemoryVault vault;
  var lose = false, phone = '+967770000001';

  Future<void> open(WidgetTester tester) async {
    sent = []; lose = false; phone = '+967770000001'; vault = MemoryVault()..value = session();
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    http.Response refused(int status, String title) => http.Response(jsonEncode({'type': 'about:blank', 'title': title, 'status': status, 'code': 'verification_invalid', 'traceId': 't'}), status,
      headers: {'content-type': 'application/problem+json; charset=utf-8'});
    final deps = AppDependencies(role: 'rider', enableAccountPrivacy: true, baseUri: Uri.parse('https://api.test'), vault: vault,
      transport: MockClient((r) async {
        final path = r.url.path.replaceFirst('/api/v1', '');
        Profile profile() => Profile(id: session().actorId, fullName: 'راكب حقيقي', phone: phone, status: 'active', version: phone.endsWith('9') ? 5 : 4);
        if (path == '/me') return jsonResponse(profile().toJson());
        if (path == '/auth/logout') return http.Response('', 401);
        if (r.method == 'GET') return http.Response('', 503);
        sent.add(r);
        if (lose) { lose = false; throw http.ClientException('lost'); }
        final body = r.body.isEmpty ? const {} : jsonDecode(r.body) as Map;
        if (path.endsWith('challenge')) {
          return jsonResponse(OtpChallenge(challengeId: challengeId, expiresAt: DateTime.now().toUtc().add(const Duration(minutes: 5)), resendAfter: DateTime.now().toUtc()).toJson());
        }
        if (body['code'] != '123456') return refused(400, 'رمز التحقق غير صحيح أو انتهت صلاحيته');
        if (path == '/me/deletion') return jsonResponse(DeletionReceipt(requestId: challengeId, status: 'requested', requestedAt: DateTime.now().toUtc()).toJson());
        phone = '+967770000009';
        return jsonResponse(profile().toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'rider', screens: nuqlaScreens, start: 1, home: 13, dependencies: deps));
    await until(tester, find.text('+967770000001'));
  }

  testWidgets('original 52 deletes the account only with a code and a confirmation', (tester) async {
    await open(tester);
    await tapKey(tester, 'rider-13-fig-32:2546'); await until(tester, screen(52));
    expect(find.text('تسوية الرصيد أولاً'), findsNothing);
    expect(sent, isEmpty);
    await tapKey(tester, 'privacy-reason');
    await until(tester, find.text('الخصوصية'));
    await tester.tap(find.text('الخصوصية')); await tester.pumpAndSettle();
    await tapKey(tester, 'privacy-send');
    await until(tester, find.byKey(const ValueKey('design-field-privacy-code')));
    Future<void> submit(String code) async {
      await tester.enterText(find.byKey(const ValueKey('design-field-privacy-code')), code);
      await tapKey(tester, 'rider-52-local-1-11-20-754');
      await until(tester, find.byKey(const ValueKey('change-delete')));
      await tester.tap(find.byKey(const ValueKey('change-delete')));
    }
    await submit('654321');
    await until(tester, find.textContaining('رمز التحقق غير صحيح'));
    expect(vault.value, isNotNull);
    lose = true;
    await submit('123456');
    await until(tester, find.byType(SnackBar));
    expect(vault.value, isNotNull);
    await submit('123456');
    await until(tester, find.text('استلمنا طلب الحذف'));
    expect(sent, hasLength(4));
    expect(sent[2].headers['idempotency-key'], sent[3].headers['idempotency-key']);
    expect(jsonDecode(sent[3].body), {'reasonCode': 'privacy', 'challengeId': challengeId, 'code': '123456'});
    await tester.tap(find.text('حسنًا'));
    await until(tester, screen(1));
    expect(vault.value, isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 13 changes the phone after a code sent to the new number', (tester) async {
    await open(tester);
    await tapKey(tester, 'privacy-phone');
    await until(tester, find.byKey(const ValueKey('change-value')));
    await tester.enterText(find.byKey(const ValueKey('change-value')), '770000009');
    await tester.tap(find.byKey(const ValueKey('change-next')));
    for (final code in ['000000', '123456']) {
      await until(tester, find.textContaining('الرمز المرسل إلى'));
      await tester.enterText(find.byKey(const ValueKey('change-value')), code);
      await tester.tap(find.byKey(const ValueKey('change-next')));
      await tester.pump(const Duration(milliseconds: 400));
    }
    await until(tester, find.text('+967770000009'));
    expect(jsonDecode(sent.first.body), {'newPhone': '+967770000009'});
    expect(sent, hasLength(3));
    expect(sent.last.headers['if-match'], '"4"');
    await tester.pumpWidget(const SizedBox());
  });
}
