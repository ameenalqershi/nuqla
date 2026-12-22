import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, jsonResponse, session, tapKey;

/// Lets the answers of the pretended server arrive.
Future<void> settle(WidgetTester tester) async {
  await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 60)));
  await tester.pumpAndSettle();
}

/// Signing in on the original control 38: nothing that was typed is lost, and the password can be seen.
void main() {
  const enter = 'control-38-fig-19:2412', back = 'control-38-fig-19:2595';
  Finder field(String key) => find.byKey(ValueKey('design-field-$key'));
  String typed(WidgetTester tester, String key) => tester.widget<TextField>(field(key)).controller!.text;
  bool cursorIn(WidgetTester tester, String key) => tester.widget<TextField>(field(key)).focusNode!.hasFocus;

  Future<List<Map<String, dynamic>>> open(WidgetTester tester, http.Response Function(int attempt) answer) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final sent = <Map<String, dynamic>>[];
    final deps = AppDependencies(
      role: 'control',
      baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault(),
      transport: MockClient((r) async {
        if (r.url.path != '/api/v1/auth/admin') return http.Response('{}', 404);
        sent.add(jsonDecode(r.body) as Map<String, dynamic>);
        return answer(sent.length);
      }),
    );
    addTearDown(deps.dispose);
    await tester.pumpWidget(
      NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 1, dependencies: deps),
    );
    await tester.pumpAndSettle();
    return sent;
  }

  http.Response refused() => http.Response(
    jsonEncode({
      'type': 'https://httpstatuses.com/401',
      'title': 'تعذّر تسجيل الدخول؛ تحقق من بياناتك ورمز المصادقة',
      'status': 401,
      'code': 'invalid_credentials',
      'traceId': 'trace-1',
    }),
    401,
    headers: {'content-type': 'application/problem+json; charset=utf-8'},
  );

  testWidgets('a refusal keeps the email and the password, and only the code is typed again', (tester) async {
    final sent = await open(tester, (attempt) => attempt == 1 ? refused() : jsonResponse(session().toJson()));
    await tester.enterText(field('admin-email'), 'admin@example.com');
    await tester.enterText(field('admin-secret'), 'wrong-password');
    expect(field('admin-code'), findsNothing);
    await tapKey(tester, enter);
    expect(typed(tester, 'admin-secret'), 'wrong-password');
    expect(cursorIn(tester, 'admin-code'), isTrue);

    await tapKey(tester, enter);
    expect(find.text('أدخل رمز المصادقة المكوّن من 6 أرقام'), findsOneWidget);
    expect(sent, isEmpty);

    await tester.enterText(field('admin-code'), '111111');
    await tapKey(tester, enter);
    expect(find.text('البريد أو كلمة المرور أو الرمز غير صحيح. صحّحها واكتب الرمز الجديد.'), findsOneWidget);
    expect(typed(tester, 'admin-email'), 'admin@example.com');
    expect(typed(tester, 'admin-secret'), 'wrong-password');
    expect(typed(tester, 'admin-code'), '');
    expect(cursorIn(tester, 'admin-code'), isTrue);

    await tester.enterText(field('admin-secret'), 'strong-password');
    await tester.enterText(field('admin-code'), '222222');
    await tapKey(tester, enter);
    expect(sent.last, {'email': 'admin@example.com', 'password': 'strong-password', 'otpCode': '222222'});
    expect(find.byKey(const ValueKey('screen-1')), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a lost connection keeps the code as well', (tester) async {
    await open(tester, (_) => throw http.ClientException('lost'));
    await tester.enterText(field('admin-email'), 'admin@example.com');
    await tester.enterText(field('admin-secret'), 'strong-password');
    await tapKey(tester, enter);
    await tester.enterText(field('admin-code'), '123456');
    await tapKey(tester, enter);
    expect(find.textContaining('تعذّر الاتصال'), findsOneWidget);
    expect(typed(tester, 'admin-code'), '123456');
  });

  testWidgets('the password is shown and hidden by its button', (tester) async {
    await open(tester, (_) => refused());
    await tester.enterText(field('admin-secret'), 'strong-password');
    bool hidden() => tester.widget<TextField>(field('admin-secret')).obscureText;
    expect(hidden(), isTrue);
    final button = find.byKey(const ValueKey('admin-secret-reveal'));
    expect(tester.getSize(button), const Size(48, 48));
    expect(tester.getRect(button).overlaps(tester.getRect(field('admin-secret'))), isFalse);
    await tester.tap(button);
    await tester.pumpAndSettle();
    expect(hidden(), isFalse);
    expect(find.byTooltip('إخفاء كلمة المرور'), findsOneWidget);
    await tester.tap(button);
    await tester.pumpAndSettle();
    expect(hidden(), isTrue);
    expect(typed(tester, 'admin-secret'), 'strong-password');
  });

  testWidgets('Enter leads through the form and signs in', (tester) async {
    final sent = await open(tester, (_) => jsonResponse(session().toJson()));
    await tester.enterText(field('admin-email'), 'admin@example.com');
    await tester.testTextInput.receiveAction(TextInputAction.next);
    await tester.pumpAndSettle();
    expect(cursorIn(tester, 'admin-secret'), isTrue);
    await tester.enterText(field('admin-secret'), 'strong-password');
    await tester.testTextInput.receiveAction(TextInputAction.done);
    await settle(tester);
    expect(cursorIn(tester, 'admin-code'), isTrue);
    await tester.enterText(field('admin-code'), '123456');
    await tester.testTextInput.receiveAction(TextInputAction.done);
    await settle(tester);
    expect(sent, hasLength(1));
    expect(find.byKey(const ValueKey('screen-1')), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('what is missing is named and gets the cursor; the arrow leaves the code step', (tester) async {
    final sent = await open(tester, (_) => refused());
    await tapKey(tester, enter);
    expect(find.text('أدخل بريدك الإلكتروني'), findsOneWidget);
    expect(cursorIn(tester, 'admin-email'), isTrue);
    await tester.enterText(field('admin-email'), 'admin');
    await tapKey(tester, enter);
    expect(find.text('البريد الإلكتروني غير صحيح'), findsOneWidget);
    await tester.enterText(field('admin-email'), 'admin@example.com');
    await tapKey(tester, enter);
    expect(find.text('أدخل كلمة المرور'), findsOneWidget);
    expect(cursorIn(tester, 'admin-secret'), isTrue);
    await tester.enterText(field('admin-secret'), 'strong-password');
    await tapKey(tester, enter);
    expect(field('admin-code'), findsOneWidget);
    await tapKey(tester, back);
    expect(field('admin-code'), findsNothing);
    expect(typed(tester, 'admin-secret'), 'strong-password');
    expect(sent, isEmpty);
  });
}
