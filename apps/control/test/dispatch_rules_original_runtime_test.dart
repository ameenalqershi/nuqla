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

Finder screen(int n) => find.byKey(ValueKey('screen-$n'));
Finder input(String key) => find.byKey(ValueKey('design-field-rules-$key'));
const ruleId = '6f0c8c0e-5d0b-4b57-9a43-1f5d2f6f7a10';

void main() {
  late List<http.Request> sent;
  late DispatchRule rule;
  var lose = false;
  DispatchRule make(int version, int eta, int distance, int radius) => DispatchRule(id: ruleId, radiusMeters: radius, offerTimeoutSeconds: 20, maxAttempts: 5,
    version: version, etaWeightBasisPoints: eta, distanceWeightBasisPoints: distance, ratingWeightBasisPoints: 1500, fairnessWeightBasisPoints: 2000);

  Future<void> open(WidgetTester tester, List<String> grants) async {
    sent = []; rule = make(1, 4000, 2500, 5000); lose = false;
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final deps = AppDependencies(role: 'control', enableDispatchRules: true, baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = controlSession(grants),
      transport: MockClient((r) async {
        if (!r.url.path.startsWith('/api/v1/dispatch-rules')) return http.Response('', 503);
        if (r.method == 'GET') return jsonResponse(DispatchRulePage(items: [rule]).toJson());
        sent.add(r);
        if (r.headers['if-match'] != '"${rule.version}"') {
          return http.Response(jsonEncode({'type': 'about:blank', 'title': 'changed', 'status': 412, 'code': 'version_conflict', 'traceId': 't'}), 412,
            headers: {'content-type': 'application/problem+json; charset=utf-8'});
        }
        rule = DispatchRule.fromJson({...jsonDecode(r.body) as Map<String, dynamic>, 'id': ruleId, 'version': rule.version + 1});
        if (lose) { lose = false; throw http.ClientException('lost'); }
        return jsonResponse(rule.toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 26, dependencies: deps));
    await ready(tester, screen(26));
    await tapKey(tester, 'control-26-local-12-14-230-83');
    await ready(tester, screen(14));
  }
  Future<void> save(WidgetTester tester) async {
    await tapKey(tester, 'control-31-fig-32:2880');
    await ready(tester, find.byKey(const ValueKey('change-save')));
    await tester.tap(find.byKey(const ValueKey('change-save')));
  }

  testWidgets('original 14 and 31 show and change the real dispatch rules', (tester) async {
    await open(tester, ['dsp-01.listDispatchRules', 'dsp-01.updateDispatch']);
    await ready(tester, find.text('5 كم • 20 ثانية'));
    await tapKey(tester, 'control-14-fig-19:2282'); await ready(tester, screen(31));
    expect(tester.widget<TextField>(input('timeout')).controller!.text, '20');
    await tester.enterText(input('eta'), '50');
    await tapKey(tester, 'control-31-fig-32:2880');
    await ready(tester, find.textContaining('مجموع الأوزان 110%'));
    expect(sent, isEmpty);
    await tester.enterText(input('distance'), '١٥');
    await tester.enterText(input('radius'), '3.5');
    lose = true;
    await save(tester);
    await ready(tester, find.textContaining('تعذّر الاتصال'));
    // The change was stored although its reply was lost; a second try finds it.
    await save(tester);
    await ready(tester, screen(49));
    expect(sent, hasLength(2));
    expect(jsonDecode(sent.last.body), {'radiusMeters': 3500, 'offerTimeoutSeconds': 20, 'maxAttempts': 5, 'etaWeightBasisPoints': 5000,
      'distanceWeightBasisPoints': 1500, 'ratingWeightBasisPoints': 1500, 'fairnessWeightBasisPoints': 2000});
    await tester.tap(find.text('متابعة')); await tester.pumpAndSettle();
    await ready(tester, find.text('3.5 كم • 20 ثانية'));
    expect(find.text('وزن 50%'), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 31 shows a colleague\'s newer rules and 14 respects the permission', (tester) async {
    await open(tester, ['dsp-01.listDispatchRules', 'dsp-01.updateDispatch']);
    await ready(tester, find.text('وزن 40%'));
    await tapKey(tester, 'control-14-fig-19:2282'); await ready(tester, screen(31));
    rule = make(2, 3000, 3500, 8000);
    await tester.enterText(input('radius'), '4');
    await save(tester);
    await ready(tester, screen(51));
    await tapKey(tester, 'control-51-fig-32:2900'); await ready(tester, screen(31));
    expect(tester.widget<TextField>(input('radius')).controller!.text, '8');
    await tester.pumpWidget(const SizedBox()); await tester.pumpAndSettle();
    await open(tester, ['dsp-01.listDispatchRules']);
    await ready(tester, find.text('وزن 40%'));
    await tapKey(tester, 'control-14-fig-19:2282');
    await ready(tester, find.textContaining('ليست لديك صلاحية'));
    expect(screen(31), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });
}
