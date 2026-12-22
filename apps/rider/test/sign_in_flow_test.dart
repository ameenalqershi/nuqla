import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, jsonResponse, tapKey;

/// Lets the answers of the pretended server arrive.
Future<void> settle(WidgetTester tester) async {
  await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 60)));
  await tester.pumpAndSettle();
}

/// The code of a rider on the original 11, 12 and 49: seen while typed, corrected, and sent again.
void main() {
  Finder field(String key) => find.byKey(ValueKey('design-field-$key'));
  final resend = find.byKey(const ValueKey('resend-code'));

  /// The codes the server sent, the newest last.
  Future<List<String>> open(WidgetTester tester, {required Duration wait}) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final sent = <String>[];
    final deps = AppDependencies(
      role: 'rider',
      baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault(),
      transport: MockClient((r) async {
        if (r.url.path == '/api/v1/auth/otp') {
          sent.add((jsonDecode(r.body) as Map)['phone'] as String);
          final now = DateTime.now().toUtc();
          return jsonResponse({
            'challengeId': '00000000-0000-4000-8000-00000000000${sent.length}',
            'expiresAt': now.add(const Duration(minutes: 5)).toIso8601String(),
            'resendAfter': now.add(wait).toIso8601String(),
          });
        }
        return http.Response(
          jsonEncode({
            'type': 'https://httpstatuses.com/400',
            'title': 'رمز التحقق غير صحيح أو انتهت صلاحيته',
            'status': 400,
            'code': 'verification_invalid',
            'traceId': 'trace-1',
          }),
          400,
          headers: {'content-type': 'application/problem+json; charset=utf-8'},
        );
      }),
    );
    addTearDown(deps.dispose);
    await tester.pumpWidget(
      NuqlaRuntimeApp(role: 'rider', screens: nuqlaScreens, start: 11, home: 2, dependencies: deps),
    );
    await tester.pumpAndSettle();
    await tester.enterText(field('phone'), '777123456');
    await tester.testTextInput.receiveAction(TextInputAction.done);
    await settle(tester);
    expect(find.byKey(const ValueKey('screen-12')), findsOneWidget);
    return sent;
  }

  testWidgets('the code is readable, and a refused one is typed again from an empty field', (tester) async {
    await open(tester, wait: const Duration(minutes: 1));
    expect(find.textContaining('+967777123456'), findsWidgets);
    expect(tester.widget<TextField>(field('otp')).obscureText, isFalse);
    expect(tester.widget<TextButton>(resend).onPressed, isNull);
    expect(find.textContaining('إعادة إرسال الرمز بعد'), findsOneWidget);
    await tester.enterText(field('otp'), '111111');
    await tester.testTextInput.receiveAction(TextInputAction.done);
    await settle(tester);
    expect(find.byKey(const ValueKey('screen-49')), findsOneWidget);
    await tapKey(tester, 'rider-49-fig-32:2592');
    expect(find.textContaining('يمكنك طلب رمز جديد بعد'), findsOneWidget);
    await tapKey(tester, 'rider-49-fig-32:2590');
    expect(find.byKey(const ValueKey('screen-12')), findsOneWidget);
    expect(tester.widget<TextField>(field('otp')).controller!.text, '');
    // One page of the code, so the arrow leads to the number.
    await tapKey(tester, 'rider-12-fig-19:2445');
    expect(find.byKey(const ValueKey('screen-11')), findsOneWidget);
    expect(tester.widget<TextField>(field('phone')).controller!.text, '777123456');
  });

  testWidgets('another code goes to the same number from 12 and from 49', (tester) async {
    final sent = await open(tester, wait: Duration.zero);
    await tester.tap(resend);
    await settle(tester);
    expect(sent, hasLength(2));
    await tester.enterText(field('otp'), '111111');
    await tapKey(tester, 'rider-12-fig-19:1978');
    await tapKey(tester, 'rider-49-fig-32:2592');
    expect(sent, List.filled(3, '+967777123456'));
    expect(find.byKey(const ValueKey('screen-12')), findsOneWidget);
  });
}
