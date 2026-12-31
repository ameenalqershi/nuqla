import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'settlements_original_runtime_test.dart' show MemoryVault, actor, yer;

void main() {
  Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
  Finder key(String k) => find.byKey(ValueKey(k));
  Future<void> until(WidgetTester tester, bool Function() done) async {
    for (var i = 0; i < 80 && !done(); i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
      await tester.pump(const Duration(milliseconds: 50));
    }
    expect(done(), isTrue);
    await tester.pumpAndSettle();
  }
  Future<void> see(WidgetTester tester, Finder f) => until(tester, () => f.evaluate().isNotEmpty);

  late List<Expense> kept;
  late List<http.Request> sent;
  var lose = false;
  Future<void> open(WidgetTester tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    sent = []; lose = false;
    final now = DateTime.now().toUtc();
    final deps = AppDependencies(role: 'captain', enableSettlements: true, baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault(Session(accessToken: 'live', refreshToken: 'refresh', expiresAt: now.add(const Duration(hours: 1)), actorId: actor, role: 'captain', permissions: const [])),
      transport: MockClient((r) async {
        http.Response json(Object? body) => http.Response(jsonEncode(body), 200, headers: {'content-type': 'application/json; charset=utf-8'});
        if (r.method != 'GET') sent.add(r);
        if (r.url.path == '/api/v1/expenses/summary') {
          final total = kept.fold(0, (sum, e) => sum + e.amount.minorUnits);
          return json(ExpenseSummary(totalExpenses: yer(total), netAfterExpenses: yer(1000000 - total), from: now.subtract(const Duration(days: 1)), to: now).toJson());
        }
        if (r.method == 'DELETE') { kept.removeWhere((e) => r.url.path.endsWith(e.id)); return http.Response('', 204); }
        if (r.url.path != '/api/v1/expenses') return http.Response('', 503);
        if (r.method == 'GET') return json(ExpensePage(items: kept).toJson());
        if (lose) { lose = false; return http.Response('', 503); }
        final input = ExpenseInput.fromJson(jsonDecode(r.body) as Map<String, dynamic>);
        final made = Expense(id: 'd0000000-0000-4000-8000-00000000000${kept.length}', amount: input.amount, category: input.category, incurredAt: input.incurredAt, notes: input.notes);
        kept.insert(0, made);
        return json(made.toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: 8, dependencies: deps));
    await see(tester, screen(8));
    await tester.tap(key('captain-08-local-1-49-20-677'));
    await see(tester, screen(49));
  }
  // The app leaves the year out only for the current year in Yemen, which starts three hours before the UTC one.
  final year = DateTime.now().toUtc().add(const Duration(hours: 3)).year;
  Expense cost(int n, int minor, String category) => Expense(id: 'c0000000-0000-4000-8000-00000000000$n', amount: yer(minor), category: category, incurredAt: DateTime.utc(year, 1, n, 9));

  testWidgets('a captain without costs sees no samples, writes one, and it counts once', (tester) async {
    kept = [];
    await open(tester);
    await see(tester, find.text('لا توجد مصروفات بعد'));
    expect(find.text('صيانة'), findsNothing);
    expect(find.text('10,000 ر.ي • هذا الشهر'), findsOneWidget);
    await tester.tap(key('captain-49-fig-32:2758'));
    await see(tester, screen(33));
    expect(find.text('اختر الفئة'), findsOneWidget);
    await tester.tap(key('captain-33-local-2-49-20-754'));
    await see(tester, find.text('اختر فئة المصروف'));
    expect(sent, isEmpty);
    await tester.tap(key('expense-category'));
    await see(tester, find.text('غسيل وتنظيف'));
    await tester.tap(find.text('الوقود').last);
    await until(tester, () => find.text('غسيل وتنظيف').evaluate().isEmpty);
    await tester.enterText(key('design-field-expense-amount'), '11500.50');
    await tester.enterText(key('design-field-expense-notes'), 'محطة السبعين');
    lose = true;
    await tester.tap(key('captain-33-local-2-49-20-754'));
    await until(tester, () => sent.length == 1 && find.text('حفظ المصروف').evaluate().isNotEmpty);
    expect(screen(33), findsOneWidget);
    // The message covers the button until it goes.
    await tester.pump(const Duration(seconds: 5)); await tester.pumpAndSettle();
    await tester.tap(key('captain-33-local-2-49-20-754'));
    await see(tester, find.text('\u2066-1,500.50\u2069 ر.ي • هذا الشهر'));
    expect(screen(49), findsOneWidget);
    // The lost reply is repeated as the same command.
    expect(sent.map((r) => r.headers['Idempotency-Key']).toSet(), hasLength(1));
    final body = ExpenseInput.fromJson(jsonDecode(sent.last.body) as Map<String, dynamic>);
    expect((body.category, body.amount.minorUnits, body.notes), ('fuel', 1150050, 'محطة السبعين'));
    expect(body.incurredAt.isAfter(DateTime.now()), isFalse);
    expect(find.textContaining('محطة السبعين'), findsOneWidget);
  });

  testWidgets('rows page two at a time and a wrong one can be deleted', (tester) async {
    kept = [cost(3, 50000, 'fine'), cost(2, 200000, 'maintenance'), cost(1, 70000, 'cleaning')];
    await open(tester);
    await see(tester, find.text('500 ر.ي • 3 يناير'));
    expect(find.text('2,000 ر.ي • 2 يناير'), findsOneWidget);
    await tester.fling(screen(49), const Offset(0, -300), 1000);
    await see(tester, find.text('700 ر.ي • 1 يناير'));
    await tester.tap(key('expense-row-0'));
    await see(tester, key('change-remove'));
    await tester.tap(key('change-remove'));
    await see(tester, find.text('500 ر.ي • 3 يناير'));
    expect(sent.single.method, 'DELETE');
    expect(kept.map((e) => e.category), ['fine', 'maintenance']);
    expect(find.text('2,500 ر.ي • هذا الشهر'), findsOneWidget);
  });
}
