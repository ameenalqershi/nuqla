import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_app/src/pricing/application/pricing_edit_controller.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, jsonResponse, tapKey;
import 'control_trip_original_runtime_test.dart' show controlSession, ready;

const zone = '10000000-1111-4111-8111-111111111111';
String id(int n) => '2000000$n-1111-4111-8111-111111111111';
Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
Finder input(String key) => find.byKey(ValueKey('design-field-$key'));
Money yer(int units) => Money(minorUnits: units, currency: 'YER');

void main() {
  late List<http.Request> sent;
  late bool lose;
  PricingProposal? pending;
  var startsLater = false;
  PricingRule rule(int n) => PricingRule(id: id(n), zoneId: zone, categoryId: id(n + 3), baseFare: yer(40000 + n * 10000), perKm: yer(18000),
      perMinute: yer(2000), minimumFare: yer(80000), commissionBasisPoints: 1500, enabled: true, version: 4, waitingPerMinute: yer(2000),
      peakMultiplierBasisPoints: 12000, effectiveFrom: n == 0 && startsLater ? DateTime.now().toUtc().add(const Duration(days: 2)) : DateTime.utc(2026), zoneName: 'صنعاء', pendingChange: n == 0 ? pending : null);

  Future<void> open(WidgetTester tester, {bool editor = true}) async {
    sent = []; lose = false;
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control',
      controlPricingScope: ControlPricingScope(zoneId: zone, economyCategoryId: id(3), taxiCategoryId: id(4), familyCategoryId: id(5)),
      baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = controlSession(['prc-01.listPricing',
        if (editor) ...['prc-01.updatePricing', 'prc-01.requestPricingApproval']]),
      transport: MockClient((r) async {
        if (r.method == 'GET') return jsonResponse(PricingRulePage(items: [for (var i = 0; i < 3; i++) rule(i)]).toJson());
        sent.add(r);
        if (lose) { lose = false; throw http.ClientException('lost'); }
        final body = PricingRuleInput.fromJson(jsonDecode(r.body) as Map<String, dynamic>);
        if (r.method == 'PUT') {
          pending = null;
          return jsonResponse(PricingRule(id: id(0), zoneId: zone, categoryId: id(3), baseFare: body.baseFare, perKm: body.perKm, perMinute: body.perMinute,
            minimumFare: body.minimumFare, commissionBasisPoints: body.commissionBasisPoints, enabled: true, version: 5, waitingPerMinute: body.waitingPerMinute,
            peakMultiplierBasisPoints: body.peakMultiplierBasisPoints, effectiveFrom: body.effectiveFrom).toJson());
        }
        return jsonResponse(Approval(id: id(9), actionType: 'updatePricing', resourceId: r.url.pathSegments[3], requesterId: id(8), status: 'pending', version: 1,
          commandDigest: 'a' * 64, expiresAt: body.effectiveFrom, resourceVersion: 4).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 13, dependencies: deps));
    await ready(tester, screen(13));
    await ready(tester, find.text('15% من أجرة الرحلة'));
  }
  setUp(() { pending = null; startsLater = false; });

  testWidgets('a category whose rule starts later still shows its waiting price and peak', (tester) async {
    startsLater = true;
    await open(tester);
    expect(find.textContaining('يسري'), findsOneWidget);
    expect(find.text('20 ر.ي / دقيقة'), findsOneWidget);
    expect(find.text('غير متاح'), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 30 sends only a reviewed proposal and repeats a lost reply', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-13-fig-19:2272'); await ready(tester, screen(30));
    expect(tester.widget<TextField>(input('control-pricing-detail-base')).controller!.text, '400');
    const save = 'control-30-fig-32:2878';
    await tapKey(tester, save);
    expect(find.byType(AlertDialog), findsNothing);
    await tester.enterText(input('control-pricing-detail-base'), '4.555');
    await tapKey(tester, save);
    expect(find.byType(AlertDialog), findsNothing);
    await tester.enterText(input('control-pricing-detail-base'), '٤٥٠');
    for (var attempt = 0; attempt < 2; attempt++) {
      await tapKey(tester, save);
      await ready(tester, find.textContaining('غدًا'));
      await tester.tap(find.textContaining('غدًا'));
      await ready(tester, find.text('سعر البداية: من 400 ر.ي إلى 450 ر.ي'));
      expect(find.textContaining('سعر الكيلومتر: من'), findsNothing);
      expect(sent, hasLength(attempt));
      lose = attempt == 0;
      await tester.tap(find.byKey(const ValueKey('change-send')));
      await ready(tester, attempt == 0 ? find.byType(SnackBar) : screen(13));
      expect(sent, hasLength(attempt + 1));
      await tester.pumpAndSettle();
      expect(screen(30), attempt == 0 ? findsOneWidget : findsNothing);
    }
    expect(screen(13), findsOneWidget);
    expect(sent.map((r) => r.url.path).toSet(), {'/api/v1/pricing-rules/${id(0)}/approval-requests'});
    expect(sent[0].headers['idempotency-key'], sent[1].headers['idempotency-key']);
    expect(sent[1].headers['if-match'], '"4"');
    final body = jsonDecode(sent[1].body) as Map;
    expect([body['baseFare']['minorUnits'], body['perKm']['minorUnits'], body['commissionBasisPoints']], [45000, 18000, 1500]);
    expect(DateTime.parse(body['effectiveFrom'] as String).toUtc().hour, 21);
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a colleague sees and applies exactly the proposed values', (tester) async {
    final current = pricingInput(rule(0));
    pending = PricingProposal(id: id(9), requesterId: id(8), requesterName: 'سالم', expiresAt: DateTime.now().toUtc().add(const Duration(days: 1)),
      input: PricingRuleInput(baseFare: yer(45000), perKm: current.perKm, perMinute: current.perMinute, minimumFare: current.minimumFare,
        waitingPerMinute: current.waitingPerMinute, peakMultiplierBasisPoints: 12000, commissionBasisPoints: 1200,
        effectiveFrom: DateTime.utc(2027, 1, 1, 21), enabled: true));
    final proposed = pending!.input.toJson();
    await open(tester);
    expect(find.text('400 ر.ي • تعديل بانتظار الاعتماد'), findsOneWidget);
    await tapKey(tester, 'control-13-fig-19:2272'); await ready(tester, screen(30));
    expect(input('control-pricing-detail-base'), findsNothing);
    expect(find.text('450 ر.ي'), findsOneWidget);
    await tapKey(tester, 'control-30-fig-32:2878'); await tester.pumpAndSettle();
    for (final line in ['اقترحه: سالم', 'سعر البداية: من 400 ر.ي إلى 450 ر.ي', 'العمولة: من 15% إلى 12%', 'يسري من 2/1/2027']) {
      expect(find.text(line), findsOneWidget);
    }
    expect(sent, isEmpty);
    await tester.tap(find.byKey(const ValueKey('change-approve'))); await ready(tester, screen(49));
    expect([sent.single.method, sent.single.url.path, sent.single.headers['if-match']], ['PUT', '/api/v1/pricing-rules/${id(0)}', '"4"']);
    expect(jsonDecode(sent.single.body), jsonDecode(jsonEncode(proposed)));
    await tapKey(tester, 'control-49-fig-32:2892'); await ready(tester, screen(13));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 58 proposes a commission for the chosen category and date', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-13-fig-32:2830'); await ready(tester, screen(58));
    expect(find.text('صنعاء'), findsOneWidget);
    const review = 'control-58-fig-32:2920';
    await tester.enterText(input('control-commission-rate'), '101');
    await tapKey(tester, review);
    await tester.enterText(input('control-commission-rate'), '12.5');
    await tapKey(tester, review);
    expect(find.byType(AlertDialog), findsNothing);
    await tapKey(tester, 'control-58-start');
    await ready(tester, find.textContaining('بعد أسبوع •'));
    await tester.tap(find.textContaining('بعد أسبوع •')); await tester.pumpAndSettle();
    await tapKey(tester, review); await tester.pumpAndSettle();
    expect(find.text('العمولة: من 15% إلى 12.5%'), findsOneWidget);
    await tester.tap(find.byKey(const ValueKey('change-send'))); await ready(tester, screen(13));
    final body = jsonDecode(sent.single.body) as Map;
    expect([body['commissionBasisPoints'], body['baseFare']['minorUnits']], [1250, 40000]);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 13 proposes a waiting price without touching the other values', (tester) async {
    await open(tester);
    await tapKey(tester, 'control-13-fig-19:2278');
    await ready(tester, find.textContaining('تاكسي •'));
    await tester.tap(find.textContaining('تاكسي •'));
    await ready(tester, find.byKey(const ValueKey('change-value')));
    await tester.enterText(find.byKey(const ValueKey('change-value')), '25');
    await tester.tap(find.byKey(const ValueKey('change-next')));
    await ready(tester, find.textContaining('غدًا'));
    await tester.tap(find.textContaining('غدًا'));
    await ready(tester, find.text('سعر الانتظار: من 20 ر.ي إلى 25 ر.ي'));
    expect(sent, isEmpty);
    await tester.tap(find.byKey(const ValueKey('change-send')));
    await ready(tester, find.byType(SnackBar));
    final body = jsonDecode(sent.single.body) as Map;
    expect(sent.single.url.path, '/api/v1/pricing-rules/${id(1)}/approval-requests');
    expect([body['waitingPerMinute']['minorUnits'], body['baseFare']['minorUnits'], body['commissionBasisPoints']], [2500, 50000, 1500]);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a reader cannot edit or send', (tester) async {
    await open(tester, editor: false);
    await tapKey(tester, 'control-13-fig-19:2272'); await ready(tester, screen(30));
    expect(find.byType(TextField), findsNothing);
    await tapKey(tester, 'control-30-fig-32:2878');
    expect(sent, isEmpty); expect(find.byType(AlertDialog), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  test('typed numbers are exact', () {
    expect([scaledNumber('12.5', 2), scaledNumber('١٢٫٥', 2), scaledNumber('1.2', 4), scaledNumber('0', 2)], [1250, 1250, 12000, 0]);
    expect([scaledNumber('-1', 2), scaledNumber('1.234', 2), scaledNumber('', 2), scaledNumber('1,5', 2)], everyElement(isNull));
    expect([plainNumber(12000, 4), plainNumber(45050, 2), plainNumber(5, 2), plainNumber(0, 2)], ['1.2', '450.5', '0.05', '0']);
    expect(pricingStart(DateTime.utc(2026, 12, 31, 22), 1), DateTime.utc(2027, 1, 1, 21));
  });
}
