import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, challenge, jsonResponse, tapKey;
import 'sign_in_flow_test.dart' show settle;

/// What the rider reads when the code they typed is refused, on the original 12 and 49.
void main() {
  Future<void> signIn(WidgetTester tester, http.Response Function() verify, {Future<bool> Function(String)? dial}) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(
      role: 'rider',
      baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault(),
      dial: dial,
      transport: MockClient((r) async => switch (r.url.path) {
        '/api/v1/auth/otp' => jsonResponse({
          'challengeId': challenge,
          'expiresAt': DateTime.now().toUtc().add(const Duration(minutes: 5)).toIso8601String(),
          'resendAfter': DateTime.now().toUtc().add(const Duration(seconds: 60)).toIso8601String(),
        }),
        '/api/v1/auth/otp/verify' => verify(),
        _ => throw StateError(r.url.path),
      }),
    );
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'rider', screens: nuqlaScreens, start: 11, home: 2, dependencies: deps));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const ValueKey('design-field-phone')), '777123456');
    await tapKey(tester, 'rider-11-fig-19:1976');
    expect(find.byKey(const ValueKey('screen-12')), findsOneWidget);
    await tester.enterText(find.byKey(const ValueKey('design-field-otp')), '123456');
    await tapKey(tester, 'rider-12-fig-19:1978');
  }

  http.Response problem(int status, String code, String title) => http.Response(
    jsonEncode({'type': 'https://httpstatuses.com/$status', 'title': title, 'status': status, 'code': code, 'traceId': 'trace-1'}),
    status,
    headers: {'content-type': 'application/problem+json; charset=utf-8'},
  );

  testWidgets('a wrong code opens the original screen 49', (tester) async {
    await signIn(tester, () => problem(400, 'verification_invalid', 'رمز التحقق غير صحيح أو انتهت صلاحيته'));
    expect(find.byKey(const ValueKey('screen-49')), findsOneWidget);
  });

  testWidgets('a stopped account is told so, and is not asked to check the code', (tester) async {
    await signIn(tester, () => problem(403, 'forbidden', 'حسابك موقوف. تواصل مع الدعم'));
    expect(find.byKey(const ValueKey('screen-49')), findsNothing);
    expect(find.byKey(const ValueKey('screen-12')), findsOneWidget);
    expect(find.text('حسابك موقوف. تواصل مع الدعم'), findsOneWidget);
  });

  testWidgets('a stopped account gets the number of the support, and calls it from there', (tester) async {
    final called = <String>[];
    var opens = true;
    await signIn(
      tester,
      () => problem(403, 'forbidden', 'حسابك موقوف. تواصل مع الدعم على الرقم \u2066+967700000000\u2069'),
      dial: (phone) async {
        called.add(phone);
        return opens;
      },
    );
    expect(find.text('حسابك موقوف'), findsOneWidget);
    expect(find.text('+967700000000'), findsOneWidget);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('support-call')));
    await settle(tester);
    expect(called, ['+967700000000']);
    expect(find.text('حسابك موقوف'), findsNothing);
    expect(find.byKey(const ValueKey('screen-12')), findsOneWidget);

    // Where the call cannot open, the number is still said.
    opens = false;
    await tapKey(tester, 'rider-12-fig-19:1978');
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('support-call')));
    await settle(tester);
    expect(find.text('تعذر فتح الاتصال. اطلب الرقم +967700000000'), findsOneWidget);
  });

  testWidgets('a lost connection is told as one, and the code can be sent again', (tester) async {
    await signIn(tester, () => throw http.ClientException('lost'));
    expect(find.byKey(const ValueKey('screen-49')), findsNothing);
    expect(find.byKey(const ValueKey('screen-12')), findsOneWidget);
    expect(find.textContaining('تعذّر الاتصال'), findsOneWidget);
  });
}
