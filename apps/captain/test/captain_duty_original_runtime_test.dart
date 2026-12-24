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
    expect(writes,['"4"','"5"']);
    // The refused change is read again: the screen shows the state the server holds, not an unknown one.
    expect(find.text('متاح الآن'),findsOneWidget);
    expect(find.text('الحالة غير متاحة'),findsNothing);
    await tapKey(tester,'captain-01-fig-19:2118');
    expect(find.byKey(const ValueKey('screen-21')),findsOneWidget);
    expect(writes,['"4"','"5"','"6"']);
    expect(state,'offline');
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  for (final automatic in [false, true]) {
    testWidgets('original C47/C43 take a ${automatic ? 'timed' : 'manual'} break and return to work', (tester) async {
      await tester.binding.setSurfaceSize(const Size(390,844));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      var state = 'offline', version = 4, refuse = automatic;
      DateTime? until; String? mode;
      final writes = <Map<String, dynamic>>[];
      Captain projection() => Captain(id: actor, fullName: 'كابتن فعلي', phone: '+967777123456', status: 'approved',
          availability: state, version: version, breakUntil: until, resumeMode: mode);
      final deps = AppDependencies(role: 'captain', enableCashCycle: true, baseUri: Uri.parse('https://api.test'), vault: MemoryVault()..value = session(),
        transport: MockClient((r) async {
          if (r.url.path == '/api/v1/captains/me') return jsonResponse(projection().toJson());
          expect(r.url.path, '/api/v1/captains/me/availability');
          expect(r.headers['if-match'], '"$version"');
          final body = jsonDecode(r.body) as Map<String, dynamic>;
          writes.add(body);
          if (body['state'] == 'break') {
            expect(state, 'online', reason: 'the server pauses only a working captain');
            if (refuse) { refuse = false; version++; return http.Response('stale', 412); }
          }
          state = body['state'] as String; version++;
          until = body['breakUntil'] == null ? null : DateTime.parse(body['breakUntil'] as String);
          mode = body['resumeMode'] as String?;
          return jsonResponse(projection().toJson());
        }));
      addTearDown(deps.dispose);
      Future<void> shown(int n) async {
        final finder = find.byKey(ValueKey('screen-$n'));
        for (var i = 0; i < 60 && finder.evaluate().isEmpty; i++) {
          await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
          await tester.pump(const Duration(milliseconds: 20));
        }
        await tester.pumpAndSettle();
        expect(finder, findsOneWidget);
      }
      Future<void> pick(Finder option) async {
        await tester.tap(option);
        await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
        await tester.pumpAndSettle();
      }
      await tester.pumpWidget(NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: 1, dependencies: deps));
      await shown(21);
      await tapKey(tester, 'captain-21-fig-32:2692');
      await shown(47);
      await tapKey(tester, 'break-minutes');
      await pick(find.text('30 دقيقة'));
      expect(find.text('30 دقيقة'), findsOneWidget);
      if (automatic) {
        await tapKey(tester, 'break-resume');
        await pick(find.textContaining('تلقائي'));
        expect(find.text('تلقائي'), findsOneWidget);
        // A refused break shows the state the server kept: working.
        await tapKey(tester, 'captain-47-fig-32:2756');
        await shown(1);
        expect(state, 'online');
        await tapKey(tester, 'captain-01-fig-19:2118');
        await shown(21);
        await tapKey(tester, 'captain-21-fig-32:2692');
        await shown(47);
      }
      await tapKey(tester, 'captain-47-fig-32:2756');
      await shown(43);
      final minutes = DateTime.parse(writes.last['breakUntil'] as String).difference(DateTime.now()).inSeconds / 60;
      expect((writes.last['state'], writes.last['resumeMode'], minutes > 29 && minutes <= 30), ('break', automatic ? 'automatic' : 'manual', true));
      expect(find.textContaining(automatic ? 'ثم تعود للعمل تلقائيًا' : 'ثم اضغط استئناف العمل'), findsOneWidget);
      if (automatic) {
        // The server resumed the captain once the time was over; the screen notices by itself.
        until = DateTime.now().toUtc().subtract(const Duration(seconds: 1));
        await tapKey(tester, 'captain-43-fig-32:2790');
        await shown(21);
        // Tapped outside runAsync, so that the watching timer follows the test's clock.
        await pick(find.byKey(const ValueKey('captain-21-fig-32:2692')));
        await shown(43);
        await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 100)));
        await tester.pumpAndSettle();
        expect(find.textContaining('جارٍ إعادتك'), findsOneWidget);
        state = 'online'; until = null; mode = null; version++;
        await tester.pump(const Duration(seconds: 16));
      } else {
        await tapKey(tester, 'captain-43-fig-32:2748');
        expect(writes.last['state'], 'online');
      }
      await shown(1);
      expect(find.text('متاح الآن'), findsOneWidget);
      expect(tester.takeException(), isNull);
      await tester.pumpWidget(const SizedBox());
    });
  }

  testWidgets('original C21 says why work cannot start and keeps the state the server holds', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    var reads=0;
    const reason='سجّل مركبتك أولًا وانتظر اعتمادها لتبدأ العمل';
    final deps=AppDependencies(role:'captain',enableCashCycle:true,baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r) async {
        if(r.url.path=='/api/v1/captains/me') { reads++; return jsonResponse(Captain(id:actor,fullName:'كابتن فعلي',
          phone:'+967777123456',status:'approved',availability:'offline',version:4).toJson()); }
        expect(r.url.path,'/api/v1/captains/me/availability');
        return http.Response.bytes(utf8.encode(jsonEncode({'type':'about:blank','title':reason,'status':403,'code':'forbidden',
          'traceId':'t'})),403,headers:{'content-type':'application/problem+json'});
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:1,dependencies:deps));
    for(var i=0;i<60 && find.byKey(const ValueKey('screen-21')).evaluate().isEmpty;i++) {
      await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
      await tester.pump(const Duration(milliseconds:20));
    }
    await tester.pumpAndSettle();
    final before=reads;
    await tapKey(tester,'captain-21-fig-19:2120');
    for(var i=0;i<20 && find.text(reason).evaluate().isEmpty;i++) {
      await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
      await tester.pump(const Duration(milliseconds:20));
    }
    expect(find.byKey(const ValueKey('screen-21')),findsOneWidget);
    expect(find.text(reason),findsOneWidget);
    expect(reads,greaterThan(before));
    expect(find.text('غير متصل'),findsOneWidget);
    expect(find.text('الحالة غير متاحة'),findsNothing);
    expect(find.text('تعذر التحقق من حالة الكابتن'),findsNothing);
    await tester.pumpWidget(const SizedBox());
  });
}
