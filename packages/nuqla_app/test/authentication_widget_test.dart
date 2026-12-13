import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'session_repository_test.dart' show MemoryVault, session;

void main() {
  testWidgets('phone validation, OTP entry and authenticated home use API results', (tester) async {
    var sends = 0;
    final dependencies = AppDependencies(role: 'rider', baseUri: Uri.parse('https://api.test'), vault: MemoryVault(),
      transport: MockClient((request) async {
        if (request.url.path == '/api/v1/auth/otp') {
          sends++; expect(jsonDecode(request.body)['phone'], '+967777123456');
          return http.Response(jsonEncode({'challengeId':'22222222-2222-4222-8222-222222222222','expiresAt':DateTime.now().toUtc().add(const Duration(minutes:5)).toIso8601String(),'resendAfter':DateTime.now().toUtc().add(const Duration(seconds:60)).toIso8601String()}), 200);
        }
        expect(request.url.path, '/api/v1/auth/otp/verify');
        expect(jsonDecode(request.body)['code'], '123456');
        return http.Response(jsonEncode(session(DateTime.now().toUtc().add(const Duration(minutes:15)), 'verified').toJson()), 200);
      }));
    addTearDown(dependencies.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'rider', dependencies: dependencies, homeBuilder: (_) => const Scaffold(body: Text('تم الدخول'))));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('login-submit'))); await tester.pumpAndSettle();
    expect(sends, 0); expect(find.text('أدخل رقم الهاتف المكوّن من 9 أرقام'), findsOneWidget);
    await tester.enterText(find.byKey(const ValueKey('login-phone')), '777123456');
    await tester.tap(find.byKey(const ValueKey('login-submit'))); await tester.pumpAndSettle();
    expect(sends, 1); expect(find.byKey(const ValueKey('login-code')), findsOneWidget);
    await tester.enterText(find.byKey(const ValueKey('login-code')), '123456');
    await tester.tap(find.byKey(const ValueKey('login-submit'))); await tester.pumpAndSettle();
    expect(find.text('تم الدخول'), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });
}
