import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'dart:convert';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'settlements_original_runtime_test.dart' show MemoryVault, actor, yer;

void main() {
  Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
  Future<void> until(WidgetTester tester, Finder finder) async {
    for (var i = 0; i < 60 && finder.evaluate().isEmpty; i++) {
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 10)));
      await tester.pump(const Duration(milliseconds: 50));
    }
    expect(finder, findsOneWidget);
    await tester.pumpAndSettle();
  }
  Future<void> open(WidgetTester tester, List<Incentive> goals) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'captain', enablePromotions: true, baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault(Session(accessToken: 'live', refreshToken: 'refresh', expiresAt: DateTime.now().toUtc().add(const Duration(hours: 1)), actorId: actor, role: 'captain', permissions: const [])),
      transport: MockClient((r) async {
        expect(r.url.path, '/api/v1/incentives');
        return http.Response(jsonEncode(IncentivePage(items: goals).toJson()), 200, headers: {'content-type': 'application/json; charset=utf-8'});
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: 11, dependencies: deps));
    await until(tester, screen(11));
    await tester.tap(find.byKey(const ValueKey('captain-11-local-2-13-20-705')));
    await until(tester, screen(13));
  }
  Incentive goal(int progress) => Incentive(id: 'a0000000-2222-4222-8222-222222222222', title: 'هدف الأسبوع', reward: yer(500000), progress: progress, target: 80,
      expiresAt: DateTime.utc(2026, 12, 18, 21));

  testWidgets('original 13 shows the real weekly goal and no invented tier', (tester) async {
    await open(tester, [goal(64)]);
    await until(tester, find.text('⁦64 / 80⁩ رحلة'));
    expect(find.text('هدف الأسبوع • حتى 18 ديسمبر'), findsOneWidget);
    expect(find.text('5000 ر.ي'), findsOneWidget);
    expect(find.text('المستوى الذهبي'), findsNothing);
    expect(find.text('YER 5,000'), findsNothing);
  });
  testWidgets('a reached goal says how the reward is paid', (tester) async {
    await open(tester, [goal(80)]);
    await until(tester, find.text('تحققت • 5000 ر.ي تُخصم من عمولتك'));
  });
  testWidgets('without a configured goal nothing is promised', (tester) async {
    await open(tester, const []);
    await until(tester, find.text('لا يوجد هدف هذا الأسبوع'));
    expect(find.text('لا توجد مكافأة حاليًا'), findsOneWidget);
  });
}
