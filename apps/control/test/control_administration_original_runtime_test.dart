import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, jsonResponse, tapKey;
import 'control_trip_original_runtime_test.dart' show controlSession, ready;

String id(int n) => '${n}0000000-2222-4222-8222-222222222222';
Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
const all = ['adm-02.listSettings', 'adm-02.updateSetting', 'pay-02.listFraudReviews', 'pay-02.getFraudReview', 'pay-02.decideFraudReview'];
const wallet = '{"name":"محفظة","beneficiary":"المالك","account":"0000001"}';

void main() {
  late List<http.Request> sent;
  late Map<String, Setting> settings;

  Future<void> settle(WidgetTester tester) async {
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 150)));
    await tester.pumpAndSettle();
  }
  Future<void> open(WidgetTester tester, int home, {List<String> may = all}) async {
    sent = [];
    settings = {for (final s in [const Setting(key: 'support.phone', value: '', version: 1), const Setting(key: 'demand.levels', value: '5000:10000', version: 1),
      Setting(key: 'collection.wallet', value: '', version: 1, pendingValue: wallet, pendingByName: 'سالم', pendingMine: false, pendingExpiresAt: DateTime.utc(2026, 12, 20)),
      const Setting(key: 'collection.transfer', value: '', version: 1), const Setting(key: 'captain.weekly_goal', value: '80:500000', version: 3)]) s.key: s};
    var review = FraudReview(id: id(1), reference: 'F-1A2B', alertType: 'duplicate_payment', paymentId: id(2), amount: const Money(minorUnits: 800000, currency: 'YER'), accountReference: 'R-3C4D',
      evidenceSummary: 'عمليتا شحن بالمبلغ نفسه خلال 3 دقائق', status: 'pending', version: 1, accountId: id(3), accountRole: 'rider', createdAt: DateTime.utc(2026, 12, 17, 9));
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control', enableServiceSettings: true, enableRiskReviews: true, enableSystemMonitoring: true, enableDispatchRules: true, baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = controlSession(may), transport: MockClient((r) async {
        final path = r.url.path.substring('/api/v1/'.length);
        if (r.method != 'GET') {
          sent.add(r);
          final body = jsonDecode(r.body) as Map<String, dynamic>;
          if (path.startsWith('fraud-reviews/')) {
            review = FraudReview.fromJson(review.toJson()..['status'] = 'rejected'..['reasonCode'] = body['reasonCode']..['decidedAt'] = '2026-12-17T10:00:00Z'..['version'] = 2);
            return jsonResponse(review.toJson());
          }
          final key = Uri.decodeComponent(path.substring('settings/'.length)), old = settings[key]!;
          expect(r.headers['if-match'], contains('${old.version}'));
          final waits = key.startsWith('collection.') && body['approve'] != true;
          return jsonResponse((settings[key] = waits ? Setting(key: key, value: old.value, version: old.version, pendingValue: body['value'] as String, pendingMine: true)
              : Setting(key: key, value: body['value'] as String, version: old.version + 1)).toJson());
        }
        if (path == 'settings') return jsonResponse(SettingPage(items: settings.values.toList()).toJson());
        if (path == 'fraud-reviews') return jsonResponse(FraudReviewPage(items: [review]).toJson());
        return http.Response('{}', 404);
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: home, dependencies: deps));
    await ready(tester, screen(home)); await settle(tester);
  }
  Future<void> pick(WidgetTester tester, String text) async {
    await ready(tester, find.textContaining(text));
    await tester.ensureVisible(find.textContaining(text).last); await tester.pumpAndSettle();
    await tester.tap(find.textContaining(text).last); await tester.pump(); await settle(tester);
  }
  Future<void> type(WidgetTester tester, String text) async {
    await ready(tester, find.byKey(const ValueKey('change-value')));
    await tester.enterText(find.byKey(const ValueKey('change-value')), text);
    await tester.tap(find.byKey(const ValueKey('change-next'))); await settle(tester);
  }
  Future<void> menu(WidgetTester tester) async { await tapKey(tester, 'control-25-fig-19:2358'); await ready(tester, find.text('قواعد توزيع الطلبات')); }
  Future<void> close(WidgetTester tester) async {
    ScaffoldMessenger.of(tester.element(find.byType(Scaffold).first)).clearSnackBars(); await tester.pumpAndSettle();
    expect(tester.takeException(), isNull); await tester.pumpWidget(const SizedBox());
  }

  testWidgets('the support number and the demand levels are saved after a review', (tester) async {
    await open(tester, 25);
    await menu(tester); await pick(tester, 'رقم الدعم'); await type(tester, '12'); expect(sent, isEmpty);
    await ready(tester, find.text('اكتب رقمًا صحيحًا'));
    await menu(tester); await pick(tester, 'رقم الدعم'); await type(tester, '771234567');
    expect(sent, isEmpty); await pick(tester, 'حفظ');
    expect(jsonDecode(sent.single.body), {'value': '+967771234567'}); await ready(tester, find.text('حُفظ التغيير'));
    await menu(tester); await pick(tester, 'حدود الطلب'); await type(tester, '٠٫٦'); await type(tester, '0.5');
    await ready(tester, find.textContaining('أكبر من المنخفض')); expect(sent, hasLength(1));
    await menu(tester); await pick(tester, 'حدود الطلب'); await type(tester, '٠٫٦'); await type(tester, '1.2'); await pick(tester, 'حفظ');
    expect(jsonDecode(sent.last.body), {'value': '6000:12000'});
    await menu(tester); await pick(tester, 'هدف الكابتن'); await pick(tester, 'إيقاف الهدف'); await pick(tester, 'إرسال للاعتماد');
    expect(jsonDecode(sent.last.body), {'value': ''});
    await menu(tester); await pick(tester, 'قواعد توزيع الطلبات'); await ready(tester, screen(14));
    await close(tester);
  });

  testWidgets('a payment destination needs a second person', (tester) async {
    await open(tester, 25);
    await menu(tester); await pick(tester, 'السداد عبر حوالة');
    await type(tester, 'شركة صرافة'); await type(tester, 'المالك'); await type(tester, '0000009');
    await ready(tester, find.textContaining('يلزم اعتماد موظف آخر')); await pick(tester, 'إرسال للاعتماد');
    expect(jsonDecode((jsonDecode(sent.single.body) as Map)['value'] as String), {'name': 'شركة صرافة', 'beneficiary': 'المالك', 'account': '0000009'});
    await ready(tester, find.textContaining('أُرسل للاعتماد'));
    await menu(tester); await pick(tester, 'السداد عبر حوالة'); await ready(tester, find.textContaining('أنت من اقترح'));
    expect(find.text('اعتماد'), findsNothing); await pick(tester, 'رجوع');
    await menu(tester); await pick(tester, 'السداد عبر محفظة'); await ready(tester, find.textContaining('اقترحه: سالم'));
    await tester.tap(find.byKey(const ValueKey('change-approve'))); await settle(tester);
    expect(jsonDecode(sent.last.body), {'value': wallet, 'approve': true});
    await close(tester);
  });

  testWidgets('an unusual operation is reviewed and blocks nobody', (tester) async {
    await open(tester, 20);
    expect(find.text('1 للمراجعة'), findsOneWidget);
    await tapKey(tester, 'control-20-fig-19:2330'); await pick(tester, 'دفع متكرر'); await ready(tester, screen(42));
    for (final text in ['دفع متكرر', '8000.00 ر.ي', 'R-3C4D', 'عمليتا شحن بالمبلغ نفسه خلال 3 دقائق', 'بانتظار المراجعة']) { expect(find.text(text), findsOneWidget); }
    expect(find.textContaining('F-1002'), findsNothing);
    await tester.pumpAndSettle(); // shot 42
    await tapKey(tester, 'control-42-fig-32:2968'); await pick(tester, 'احتيال مؤكد');
    await ready(tester, find.textContaining('لا يوقف هذا الحساب')); expect(sent, isEmpty);
    await pick(tester, 'حفظ القرار');
    expect(jsonDecode(sent.single.body), {'decision': 'reject', 'reasonCode': 'confirmed_fraud'}); expect(find.text('مؤكدة • احتيال مؤكد'), findsOneWidget);
    await tapKey(tester, 'control-42-fig-32:2968'); await ready(tester, find.textContaining('اتُخذ القرار')); expect(sent, hasLength(1));
    await close(tester);
  });

  testWidgets('staff without the permission see neither', (tester) async {
    await open(tester, 20, may: const ['trp-01.listTrips']);
    expect(find.text('خارج صلاحياتك'), findsOneWidget);
    await tapKey(tester, 'control-20-fig-19:2330'); await ready(tester, find.text('هذا الإجراء خارج صلاحياتك'));
    await close(tester);
  });
}
