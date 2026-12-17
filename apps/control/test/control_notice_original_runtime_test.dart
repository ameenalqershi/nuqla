import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, jsonResponse;
import 'control_trip_original_runtime_test.dart' show controlSession, ready;
import 'control_zone_original_runtime_test.dart' show close, id, input, screen;

const review = 'control-60-fig-32:2924', confirm = 'control-61-fig-32:2926';

void main() {
  late List<http.Request> sent;
  var recipients = 3, loseReply = false, cities = 1;
  Future<void> open(WidgetTester tester, {List<String> may = const ['eng-02.previewNotification', 'eng-02.sendNotification']}) async {
    sent = [];
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control', enableNotices: true, baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = controlSession(may),
      transport: MockClient((r) async {
        if (r.url.path == '/api/v1/cities') {
          return jsonResponse(CityPage(items: [for (var i = 0; i < cities; i++) City(id: id(7 - i), name: const ['صنعاء', 'عدن'][i], enabled: true)]).toJson());
        }
        if (r.method != 'POST') return http.Response('{}', 404);
        sent.add(r);
        if (r.url.path.endsWith('/preview')) {
          final body = NoticeInput.fromJson(jsonDecode(r.body) as Map<String, dynamic>);
          return jsonResponse(NoticePreview(id: id(5), recipientCount: recipients, audience: body.audience, cityId: body.cityId,
              expiresAt: DateTime.now().toUtc().add(const Duration(minutes: 10))).toJson());
        }
        if (loseReply) { loseReply = false; return http.Response('{}', 503); }
        return jsonResponse(Notice(id: id(5), title: 't', body: 'b', kind: 'broadcast', createdAt: DateTime.now().toUtc()).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 26, dependencies: deps));
    await ready(tester, screen(26));
  }
  Future<void> press(WidgetTester tester, String key) async {
    await tester.tap(find.byKey(ValueKey(key)));
    await tester.pumpAndSettle();
  }
  Future<void> write(WidgetTester tester) async {
    await tester.enterText(input('notice-title'), 'إغلاق طريق');
    await press(tester, 'notice-body');
    await ready(tester, find.byKey(const ValueKey('change-value')));
    await tester.enterText(find.byKey(const ValueKey('change-value')), 'استخدموا الطريق الشمالي');
    await press(tester, 'change-next');
  }
  setUp(() { recipients = 3; loseReply = false; cities = 1; });

  testWidgets('original 60 and 61 send one reviewed notice and 49 reports it', (tester) async {
    loseReply = true;
    await open(tester);
    await press(tester, 'control-26-fig-32:2814');
    await ready(tester, screen(60)); await ready(tester, find.text('صنعاء'));
    await press(tester, review);
    await ready(tester, find.text('اكتب العنوان والنص'));
    expect(sent, isEmpty);
    await write(tester);
    ScaffoldMessenger.of(tester.element(screen(60))).clearSnackBars(); await tester.pumpAndSettle();
    await press(tester, review);
    await ready(tester, screen(61));
    expect(find.text('3 كباتن'), findsOneWidget);
    expect(find.text('استخدموا الطريق الشمالي'), findsOneWidget);
    expect(find.textContaining('386'), findsNothing);
    final body = jsonDecode(sent.single.body) as Map<String, dynamic>;
    expect((body['audience'], body['cityId'], body['title']), ('captains', id(7), 'إغلاق طريق'));
    // The first reply is lost; repeating it uses the same key.
    await press(tester, confirm);
    for (var i = 0; i < 40 && find.text('جارٍ الإرسال').evaluate().isNotEmpty || sent.length < 2; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20))); await tester.pump();
    }
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 50))); await tester.pumpAndSettle();
    expect(screen(61), findsOneWidget);
    expect(find.text('تأكيد الإرسال'), findsOneWidget);
    ScaffoldMessenger.of(tester.element(screen(61))).clearSnackBars(); await tester.pumpAndSettle();
    await press(tester, confirm);
    await ready(tester, screen(49));
    expect(sent[1].headers['idempotency-key'], sent[2].headers['idempotency-key']);
    expect(find.text('تم إرسال الإشعار'), findsNWidgets(2));
    expect(find.textContaining('3 كباتن'), findsOneWidget);
    await press(tester, 'control-49-fig-32:2892');
    await ready(tester, screen(26));
    await close(tester);
  });

  testWidgets('an empty audience is not sent and several cities must be chosen', (tester) async {
    recipients = 0; cities = 2;
    await open(tester);
    await press(tester, 'control-26-fig-32:2814');
    await ready(tester, find.text('اختر المدينة'));
    await write(tester);
    await press(tester, review);
    await ready(tester, find.text('اختر المدينة أولًا'));
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 100))); await tester.pumpAndSettle();
    await press(tester, 'notice-city');
    await ready(tester, find.text('كل المدن'));
    await tester.tap(find.text('كل المدن')); await tester.pumpAndSettle();
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 50))); await tester.pumpAndSettle();
    ScaffoldMessenger.of(tester.element(screen(60))).clearSnackBars(); await tester.pumpAndSettle();
    expect(find.text('كل المدن'), findsOneWidget);
    await press(tester, review);
    await ready(tester, find.text('لا يوجد أحد في هذا الجمهور'));
    expect(screen(60), findsOneWidget);
    expect((jsonDecode(sent.single.body) as Map<String, dynamic>).containsKey('cityId'), isFalse);
    await close(tester);
  });

  testWidgets('without the permission the composer stays closed', (tester) async {
    await open(tester, may: const []);
    await press(tester, 'control-26-fig-32:2814');
    await ready(tester, find.text('ليست لديك صلاحية إرسال الإشعارات'));
    expect(screen(60), findsNothing);
    await close(tester);
  });
}
