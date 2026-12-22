import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, jsonResponse, tapKey;

/// Lets the answers of the pretended server arrive.
Future<void> settle(WidgetTester tester) async {
  await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 60)));
  await tester.pumpAndSettle();
}

/// Signing in on the original captain 44, where the number and the code share one page.
void main() {
  const enter = 'captain-44-fig-32:2750', back = 'captain-44-fig-32:2792';
  Finder field(String key) => find.byKey(ValueKey('design-field-$key'));
  final resend = find.byKey(const ValueKey('resend-code'));

  testWidgets('a wrong number is corrected, and the code goes to the new one', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final sent = <String>[];
    final deps = AppDependencies(
      role: 'captain',
      baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault(),
      transport: MockClient((r) async {
        sent.add((jsonDecode(r.body) as Map)['phone'] as String);
        final now = DateTime.now().toUtc();
        return jsonResponse({
          'challengeId': '00000000-0000-4000-8000-00000000000${sent.length}',
          'expiresAt': now.add(const Duration(minutes: 5)).toIso8601String(),
          'resendAfter': now.toIso8601String(),
        });
      }),
    );
    addTearDown(deps.dispose);
    await tester.pumpWidget(
      NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: 1, dependencies: deps),
    );
    await tester.pumpAndSettle();
    expect(resend, findsNothing);
    await tester.enterText(field('phone'), '777123456');
    await tapKey(tester, enter);
    expect(tester.widget<TextField>(field('otp')).focusNode!.hasFocus, isTrue);
    expect(tester.widget<TextField>(field('otp')).obscureText, isFalse);
    // Nothing that can be pressed lies under the new controls.
    final below = tester.getRect(find.byKey(const ValueKey('resend-code')));
    for (final action in nuqlaScreens[44]!.actions) {
      final button = find.byKey(ValueKey(action.id));
      if (button.evaluate().isNotEmpty) expect(tester.getRect(button).overlaps(below), isFalse, reason: action.id);
    }
    await tester.tap(resend);
    await settle(tester);
    expect(sent, ['+967777123456', '+967777123456']);

    await tester.enterText(field('otp'), '12');
    await tester.enterText(field('phone'), '777123457');
    await tester.pumpAndSettle();
    expect(resend, findsNothing);
    expect(tester.widget<TextField>(field('otp')).controller!.text, '');
    await tapKey(tester, enter);
    expect(sent.last, '+967777123457');

    // The arrow gives the number back as it was typed.
    await tapKey(tester, back);
    expect(resend, findsNothing);
    expect(tester.widget<TextField>(field('phone')).controller!.text, '777123457');
    expect(tester.widget<TextField>(field('phone')).focusNode!.hasFocus, isTrue);
  });
}
