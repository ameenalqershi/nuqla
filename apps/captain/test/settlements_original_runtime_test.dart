import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';

const actor = '11111111-1111-4111-8111-111111111111';
class MemoryVault implements SessionVault {
  MemoryVault(this.value);
  Session? value;
  @override Future<Session?> read() async => value;
  @override Future<void> write(Session s) async { value = s; }
  @override Future<void> clear() async { value = null; }
}
Money yer(int minor) => Money(minorUnits: minor, currency: 'YER');

/// [week] counts back from the week of 5–11 December 2026 in Yemen.
Settlement settlement(int week, String status, {String owner = actor}) => Settlement(
  id: '${'abc'[week]}0000000-2222-4222-8222-222222222222', captainId: owner, gross: yer(100000), commission: yer(15000 + week * 100), net: yer(85000),
  status: status, version: switch (status) { 'paid' => 3, 'approved' => 2, _ => 1 }, cashCollected: yer(100000),
  periodFrom: DateTime.utc(2026, 12, 4 - 7 * week, 21), periodTo: DateTime.utc(2026, 12, 11 - 7 * week, 21), referenceNumber: 'NU-S-$week',
  collectionMethod: status == 'paid' ? 'office' : null, externalReference: status == 'paid' ? 'R-100' : null,
  paidAt: status == 'paid' ? DateTime.utc(2026, 12, 13, 9) : null,
  collectionChannels: status != 'approved' || !channels ? null : const [
    CollectionChannel(method: 'transfer', name: 'شركة الاختبار', beneficiary: 'نقلة', account: '100200'),
    CollectionChannel(method: 'wallet', name: 'محفظة الاختبار', beneficiary: 'نقلة', account: '777000'),
    CollectionChannel(method: 'office', name: 'مكتب نقلة', address: 'شارع الاختبار', hours: '8 - 4')]);
bool channels = true;

void main() {
  late List<Settlement> rows;
  late List<String> sent;
  Finder screen(int n) => find.byKey(ValueKey('screen-$n'));

  Future<void> until(WidgetTester tester, Finder finder) async {
    for (var i = 0; i < 60; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
      await tester.pump(const Duration(milliseconds: 50));
      if (finder.evaluate().isNotEmpty) { await tester.pumpAndSettle(); return; }
    }
    fail('Not reached: $finder');
  }
  Future<void> press(WidgetTester tester, String key) async {
    await tester.tap(find.byKey(ValueKey(key))); await tester.pump();
  }
  Future<void> open(WidgetTester tester) async {
    sent = [];
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final now = DateTime.now().toUtc();
    final deps = AppDependencies(role: 'captain', enableSettlements: true, baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault(Session(accessToken: 'live', refreshToken: 'refresh', expiresAt: now.add(const Duration(hours: 1)), actorId: actor, role: 'captain', permissions: const [])),
      transport: MockClient((r) async {
        sent.add('${r.method} ${r.url.path}');
        final path = r.url.path;
        final Map<String, dynamic> body;
        if (path == '/api/v1/wallet') {
          body = Wallet(id: actor, available: yer(0), held: yer(0), version: 1, updatedAt: now).toJson();
        } else if (path == '/api/v1/wallet/entries') {
          body = const LedgerEntryPage(items: []).toJson();
        } else if (path == '/api/v1/notifications') {
          body = NoticePage(items: [Notice(id: rows.first.id, title: 'تسوية جاهزة للسداد', body: 'اعتُمدت تسوية أسبوعك.', kind: 'settlement',
            createdAt: now, readAt: now, resourceId: rows.first.id, resourceKind: 'settlement')]).toJson();
        } else if (path == '/api/v1/settlements') {
          body = SettlementPage(items: rows).toJson();
        } else if (path.startsWith('/api/v1/settlements/')) {
          body = rows.firstWhere((s) => path.endsWith(s.id)).toJson();
        } else {
          throw StateError('Unexpected $path');
        }
        return http.Response(jsonEncode(body), 200, headers: {'content-type': 'application/json; charset=utf-8'});
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: 9, dependencies: deps));
    await until(tester, screen(9));
  }

  testWidgets('original 9, 14 and 32 show what the captain owes and what was paid', (tester) async {
    rows = [settlement(0, 'pending'), settlement(1, 'approved'), settlement(2, 'paid')];
    await open(tester);
    await press(tester, 'captain-09-fig-19:2158');
    await until(tester, find.text('تسوية \u2066#A00000\u2069'));
    expect(find.text('قيد المراجعة • 150 ر.ي'), findsOneWidget);
    expect(find.text('بانتظار السداد • 151 ر.ي'), findsOneWidget);
    expect(find.text('المطلوب سداده 301 ر.ي'), findsOneWidget);
    expect(find.text('تسوية #902'), findsNothing);
    await press(tester, 'captain-14-fig-19:2170');
    await until(tester, screen(32));
    for (final text in ['التسوية \u2066#A00000\u2069', '5 – 11 ديسمبر', '150 ر.ي', '850 ر.ي', 'قيد المراجعة']) { expect(find.text(text), findsOneWidget); }
    expect(find.text('1,000.00 ر.ي'), findsNothing);
    await press(tester, 'captain-32-fig-32:2720');
    await until(tester, screen(48));
    Navigator.of(tester.element(screen(48))).pop(); await tester.pumpAndSettle();
    Navigator.of(tester.element(screen(32))).pop(); await tester.pumpAndSettle();
    // The next cards hold the older settlement.
    await tester.fling(screen(14), const Offset(0, -200), 1000); await tester.pumpAndSettle();
    expect(find.text('تسوية \u2066#C00000\u2069'), findsOneWidget);
    expect(find.byKey(const ValueKey('captain-14-fig-19:2172')), findsNothing);
    await press(tester, 'captain-14-fig-19:2170');
    await until(tester, find.text('سُددت العمولة 13 ديسمبر'));
    expect(find.text('21 – 27 نوفمبر'), findsOneWidget);
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('the commissions row opens the oldest settlement still to pay', (tester) async {
    rows = [settlement(0, 'pending'), settlement(1, 'approved'), settlement(2, 'paid')];
    await open(tester);
    await press(tester, 'captain-09-fig-19:2162');
    await until(tester, find.text('بانتظار السداد • اضغط لطرق السداد'));
    expect(find.text('التسوية \u2066#B00000\u2069'), findsOneWidget);
    expect(find.text('28 نوفمبر – 4 ديسمبر'), findsOneWidget);
    String? copied;
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, (call) async {
      if (call.method == 'Clipboard.setData') copied = (call.arguments as Map)['text'] as String;
      return null;
    });
    await press(tester, 'settle-pay');
    await until(tester, find.text('سداد 151 ر.ي'));
    expect(find.text('حوالة • شركة الاختبار'), findsOneWidget);
    expect(find.text('محفظة • محفظة الاختبار'), findsOneWidget);
    expect(find.text('شارع الاختبار\n8 - 4'), findsOneWidget);
    await press(tester, 'settle-copy-wallet');
    await until(tester, find.text('نُسخ الرقم'));
    expect(copied, '777000');
    // Without a configured place the captain is told so, never shown a sample account.
    channels = false; addTearDown(() => channels = true);
    rows = [settlement(1, 'approved')];
    Navigator.of(tester.element(screen(32))).pop(); await tester.pumpAndSettle();
    await press(tester, 'captain-09-fig-19:2162');
    await until(tester, screen(32));
    await press(tester, 'settle-pay');
    await until(tester, find.text('طرق السداد غير متاحة الآن. تواصل مع الدعم.'));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('discounts and the weekly reward reduce the commission, and may leave the company owing the captain', (tester) async {
    Settlement reduced(int week, int discount, int bonus) {
      final due = 15000 + week * 100 - discount - bonus;
      return Settlement.fromJson({...settlement(week, 'approved').toJson(), 'cashCollected': yer(100000 - discount).toJson(), 'discount': yer(discount).toJson(),
        'bonus': yer(bonus).toJson(), 'due': yer(due.abs()).toJson(), 'dueTo': due < 0 ? 'captain' : 'company'});
    }
    rows = [reduced(0, 20000, 5000), reduced(1, 4000, 0)];
    await open(tester);
    await press(tester, 'captain-09-fig-19:2158');
    await until(tester, find.text('بانتظار السداد • 100 ر.ي لك'));
    expect(find.text('بانتظار السداد • 111 ر.ي'), findsOneWidget);
    expect(find.text('عليك 111 ر.ي • لك 100 ر.ي'), findsOneWidget);
    await press(tester, 'captain-14-fig-19:2170');
    await until(tester, find.text('لك مبلغ مستحق • اضغط للتفاصيل'));
    expect(find.text('150 ر.ي • لك 100 ر.ي بعد الخصومات'), findsOneWidget);
    await press(tester, 'settle-pay');
    await until(tester, find.text('لك 100 ر.ي'));
    expect(find.textContaining('ناقص خصومات الركاب 200 ر.ي'), findsOneWidget);
    expect(find.textContaining('ناقص مكافأة الهدف 50 ر.ي'), findsOneWidget);
    // Nobody is told to pay when the company is the one who owes.
    expect(find.textContaining('شركة الاختبار'), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('nothing is invented for a new captain or from another one', (tester) async {
    rows = [];
    await open(tester);
    await press(tester, 'captain-09-fig-19:2162');
    await until(tester, find.text('لا توجد عمولات مستحقة بعد'));
    await press(tester, 'captain-09-fig-19:2158');
    await until(tester, find.text('لا توجد تسويات بعد'));
    expect(find.text('لا عمولات مطلوبة'), findsOneWidget);
    expect(find.textContaining('YER'), findsNothing);
    Navigator.of(tester.element(screen(14))).pop(); await tester.pumpAndSettle();
    rows = [settlement(0, 'pending', owner: '99999999-1111-4111-8111-111111111111')];
    await press(tester, 'captain-09-fig-19:2158');
    await until(tester, find.text('التسويات غير متاحة'));
    expect(find.textContaining('\u2066#A00000\u2069'), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('the notice of a settlement leads to the settlements', (tester) async {
    rows = [settlement(1, 'approved')];
    await open(tester);
    Navigator.of(tester.element(screen(9))).pushNamed('/screen/19');
    await until(tester, find.text('تسوية جاهزة للسداد'));
    await press(tester, 'captain-19-local-1-51-20-115');
    await until(tester, find.text('عرض التسويات'));
    await tester.tap(find.text('عرض التسويات'));
    await until(tester, screen(14));
    expect(find.textContaining('تسوية '), findsWidgets);
    expect(sent.where((x) => x.startsWith('POST')), isEmpty);
    expect(tester.takeException(), isNull);
  });
}
