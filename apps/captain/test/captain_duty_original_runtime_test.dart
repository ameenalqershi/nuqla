import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, actor, session, jsonResponse, tapKey;

void main() {
  testWidgets('original C01/C21 read actual availability, change versioned state and deny stale mutation',
      (tester) async {
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    var state='offline';
    var version=4;
    var stale=false;
    final writes=<String>[];
    Captain projection()=>Captain(id:actor,fullName:'كابتن فعلي',phone:'+967777123456',
      status:'approved',availability:state,version:version);
    final deps=AppDependencies(role:'captain',enableCashCycle:true,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r) async {
        expect(r.headers['authorization'],'Bearer access-token-verified');
        if(r.url.path=='/api/v1/captains/me') {
          expect(r.method,'GET');return jsonResponse(projection().toJson());
        }
        if(r.url.path=='/api/v1/captains/me/availability') {
          expect(r.method,'PUT');
          final expected=r.headers['if-match']!;
          writes.add(expected);
          if(stale) { stale=false; version++; return http.Response('stale',412); }
          expect(expected,'"$version"');
          state=(jsonDecode(r.body) as Map<String,dynamic>)['state'] as String;
          version++;
          return jsonResponse(projection().toJson());
        }
        throw StateError('Unexpected request: ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,
      start:44,home:1,dependencies:deps));
    for(var i=0;i<60 && find.byKey(const ValueKey('screen-21')).evaluate().isEmpty;i++) {
      await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
      await tester.pump(const Duration(milliseconds:20));
    }
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('screen-21')),findsOneWidget);
    expect(find.text('غير متصل'),findsOneWidget);
    await tapKey(tester,'captain-21-fig-19:2120');
    expect(find.byKey(const ValueKey('screen-1')),findsOneWidget);
    expect(find.text('متاح الآن'),findsOneWidget);
    expect(find.text('YER 12,450'),findsNothing);
    expect(writes,['"4"']);
    stale=true;
    await tapKey(tester,'captain-01-fig-19:2118');
    expect(find.byKey(const ValueKey('screen-1')),findsOneWidget);
    expect(find.text('متاح الآن'),findsNothing);
    expect(writes,['"4"','"5"']);
    await tapKey(tester,'captain-01-fig-19:2118');
    expect(find.byKey(const ValueKey('screen-21')),findsOneWidget);
    expect(writes,['"4"','"5"','"6"']);
    expect(state,'offline');
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
