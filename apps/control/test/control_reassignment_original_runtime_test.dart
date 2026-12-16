import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,jsonResponse,tapKey;
import 'control_trip_original_runtime_test.dart'
    show actualTrip,captainId,controlSession,permissions,ready,tripId;

const first='a1111111-1111-4111-8111-111111111111';
const second='a2222222-2222-4222-8222-222222222222';
const third='a3333333-3333-4333-8333-333333333333';
const fourth='a4444444-4444-4444-8444-444444444444';
const grants=[...permissions,'dsp-01.listDispatchCandidates','dsp-01.reassignTrip'];
const reasons={'captain_late':'تأخر الكابتن','captain_unavailable':'تعذر وصول الكابتن'};
const path='/api/v1/trips/$tripId';
DispatchCandidate candidate(String id,String name,int seconds,[double? rating])=>DispatchCandidate(
    captainId:id,displayName:name,pickupEtaSeconds:seconds,pickupDistanceMeters:900,available:true,rating:rating);
Trip changed(Trip t,{required String status,required int version})=>Trip.fromJson({
  ...t.toJson()..removeWhere((k,_)=>['captain','captainId','vehicle'].contains(k)),
  'status':status,'version':version});
http.Response problem(int status,String code,String title)=>http.Response.bytes(
    utf8.encode(jsonEncode({'type':'https://api.test/errors/$code','title':title,
      'status':status,'code':code,'traceId':'test'})),status,
    headers:{'content-type':'application/problem+json; charset=utf-8'});

final class Server {
  Server({this.sessionGrants=grants});
  final List<String> sessionGrants;
  Trip trip=actualTrip();
  final commands=<http.Request>[];
  final pages=<String?>[];
  Future<http.Response> Function(http.Request) reassign=(_)async=>throw StateError('Unexpected reassign');
  late final deps=AppDependencies(role:'control',enableControlTripRead:true,
    enableControlReassignment:true,reassignmentReasons:reasons,
    baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=controlSession(sessionGrants),
    transport:MockClient((r)async{
      if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(items:[trip]).toJson());
      if(r.url.path==path)return jsonResponse(trip.toJson());
      if(r.url.path=='$path/candidates'){
        expect(r.url.queryParameters['limit'],'3');
        final cursor=r.url.queryParameters['cursor'];pages.add(cursor);
        return jsonResponse(DispatchCandidatePage(items:cursor==null?[
            candidate(first,'كابتن أول',150,4.9),candidate(second,'كابتن ثانٍ',45),candidate(third,'كابتن ثالث',660,4.7)]:
          [candidate(fourth,'كابتن رابع',700,4.1)],
          nextCursor:cursor==null?third.replaceAll('-',''):null).toJson());
      }
      if(r.url.path=='$path/reassign'){commands.add(r);return reassign(r);}
      throw StateError('Unexpected request ${r.url.path}');
    }));
}
Future<void> start(WidgetTester tester,Server server)async{
  await tester.binding.setSurfaceSize(const Size(390,844));
  addTearDown(()=>tester.binding.setSurfaceSize(null));
  addTearDown(server.deps.dispose);
  await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,
    start:38,home:1,dependencies:server.deps));
  await ready(tester,find.byKey(const ValueKey('screen-1')));
  await tapKey(tester,'control-01-fig-19:2427');
  await ready(tester,find.text('NU-ACTUAL • الكابتن في الطريق'));
  await tapKey(tester,'control-03-fig-19:2208');
  await ready(tester,find.byKey(const ValueKey('screen-4')));
  await tapKey(tester,'control-04-fig-19:2218');
  await ready(tester,find.byKey(const ValueKey('screen-40')));
}
Future<void> openReassignment(WidgetTester tester)async{
  await tapKey(tester,'control-40-fig-19:2220');
  await ready(tester,find.text('كابتن أول'));
}
const confirm=ValueKey('control-05-fig-19:2228');
Future<void> chooseReason(WidgetTester tester,String label)async{
  await tester.tap(find.byKey(const ValueKey('design-field-reassign-reason')));
  await tester.pumpAndSettle();
  await tester.tap(find.text(label).last);
  await tester.pumpAndSettle();
}

void main(){
  testWidgets('original control 05 lists real candidates and retries a lost reply with the same command',(tester)async{
    final server=Server();
    var attempts=0;
    server.reassign=(r)async{
      if(++attempts==1)throw http.ClientException('reply lost');
      server.trip=changed(server.trip,status:'searching',version:3);
      return jsonResponse(server.trip.toJson());
    };
    await start(tester,server);await openReassignment(tester);
    expect(find.text('الرحلة NU-ACTUAL'),findsOneWidget);
    expect(find.text('3 دقائق • 4.9 • متاح'),findsOneWidget);
    expect(find.text('دقيقة • بدون تقييم • متاح'),findsOneWidget);
    expect(find.text('11 دقيقة • 4.7 • متاح'),findsOneWidget);
    for(final sample in ['سامي علي','محمد أحمد','خالد حسن','الرحلة #NU-1046']){
      expect(find.text(sample),findsNothing);
    }
    // Nothing can be sent before both explicit choices.
    expect(find.text('اختر السبب'),findsOneWidget);expect(find.byKey(confirm),findsNothing);
    await tapKey(tester,'control-05-candidate-1');
    expect(find.byKey(confirm),findsNothing);
    await chooseReason(tester,'تعذر وصول الكابتن');
    expect(find.byKey(confirm),findsOneWidget);
    await tapKey(tester,'control-05-fig-19:2228');
    await ready(tester,find.text('إعادة المحاولة'));
    // Choices are locked while the outcome is unknown.
    expect(find.byKey(const ValueKey('control-05-candidate-0')),findsNothing);
    await tapKey(tester,'control-05-fig-19:2228');
    await ready(tester,find.byKey(const ValueKey('screen-3')));
    expect(server.commands,hasLength(2));
    for(final r in server.commands){
      expect(jsonDecode(r.body),{'captainId':second,'reasonCode':'captain_unavailable'});
      expect(r.headers['if-match'],'"2"');
      expect(r.headers['idempotency-key'],server.commands.first.headers['idempotency-key']);
    }
    await ready(tester,find.text('NU-ACTUAL • قيد البحث'));
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('paging clears the choice and a refusal reloads current facts under a new key',(tester)async{
    final server=Server();
    server.reassign=(_)async{
      server.trip=Trip.fromJson({...server.trip.toJson(),'version':server.trip.version+1});
      return problem(409,'state_conflict','الكابتن البديل غير مؤهل');
    };
    await start(tester,server);await openReassignment(tester);
    await tapKey(tester,'control-05-candidate-0');
    await chooseReason(tester,'تأخر الكابتن');
    expect(find.byKey(confirm),findsOneWidget);
    await tester.fling(find.byKey(const ValueKey('screen-5')),const Offset(0,-200),1000);
    await ready(tester,find.text('كابتن رابع'));
    expect(server.pages,[null,third.replaceAll('-','')]);
    expect(find.text('كابتن أول'),findsNothing);expect(find.byKey(confirm),findsNothing);
    await tester.fling(find.byKey(const ValueKey('screen-5')),const Offset(0,200),1000);
    await ready(tester,find.text('كابتن أول'));
    await tapKey(tester,'control-05-candidate-0');
    await tapKey(tester,'control-05-fig-19:2228');
    await ready(tester,find.text('الكابتن البديل غير مؤهل'));
    expect(find.byKey(const ValueKey('screen-5')),findsOneWidget);
    expect(find.text('اختر السبب'),findsOneWidget);expect(find.byKey(confirm),findsNothing);
    await ready(tester,find.text('كابتن أول'));
    await tapKey(tester,'control-05-candidate-0');
    await chooseReason(tester,'تأخر الكابتن');
    await tapKey(tester,'control-05-fig-19:2228');
    expect(server.commands.map((r)=>r.headers['if-match']),['"2"','"3"']);
    expect(server.commands.map((r)=>r.headers['idempotency-key']).toSet(),hasLength(2));
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('reassignment stays closed without both permissions or after arrival',(tester)async{
    for(final server in [
      Server(sessionGrants:[...permissions,'dsp-01.reassignTrip']),
      Server()..trip=Trip.fromJson({...actualTrip().toJson(),'status':'arrived',
        'arrivedAt':DateTime.now().toUtc().toIso8601String()}),
    ]){
      if(server.trip.status=='arrived'){
        await tester.pumpWidget(const SizedBox());
      }
      await tester.binding.setSurfaceSize(const Size(390,844));
      addTearDown(server.deps.dispose);
      await tester.pumpWidget(NuqlaRuntimeApp(key:ValueKey(server),role:'control',screens:nuqlaScreens,
        start:38,home:1,dependencies:server.deps));
      await ready(tester,find.byKey(const ValueKey('screen-1')));
      await tapKey(tester,'control-01-fig-19:2427');
      await ready(tester,find.byKey(const ValueKey('control-03-fig-19:2208')));
      await tapKey(tester,'control-03-fig-19:2208');
      await ready(tester,find.byKey(const ValueKey('screen-4')));
      await tapKey(tester,'control-04-fig-19:2218');
      await ready(tester,find.byKey(const ValueKey('screen-40')));
      expect(find.byKey(const ValueKey('control-40-fig-19:2220')),findsNothing);
      expect(find.text('للطلبات المؤهلة'),findsNothing);
      expect(server.pages,isEmpty);
    }
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    expect(captainId,isNot(first));
    await tester.pumpWidget(const SizedBox());
  });

  test('reassignment needs the scoped read and configured reasons',(){
    AppDependencies build({bool read=true,Map<String,String>? configured})=>AppDependencies(role:'control',
      enableControlTripRead:read,enableControlReassignment:true,reassignmentReasons:configured,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault());
    expect(()=>build(read:false,configured:reasons),throwsArgumentError);
    expect(()=>build(),throwsArgumentError);
    expect(()=>build(configured:{'x':' '}),throwsArgumentError);
    build(configured:reasons).dispose();
  });
}
