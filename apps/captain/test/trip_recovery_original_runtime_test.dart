import 'dart:async';
import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,actor,session,jsonResponse,tapKey;
import 'dispatch_original_runtime_test.dart' show DispatchFixture,tripId,offerId;
import 'device_location_original_runtime_test.dart' show FakeGps;

final class MemoryCashJournal implements CashConfirmationJournal {
  final values=<String,PendingCashConfirmation>{};
  bool failWrite=false;
  @override
  Future<PendingCashConfirmation?> read(String actor) async=>values[actor];
  @override
  Future<void> write(String actor,PendingCashConfirmation value) async{
    if(failWrite)throw StateError('Storage unavailable');
    values[actor]=value;
  }
  @override
  Future<void> clear(String actor) async{values.remove(actor);}
}

final class MemoryCommandJournal implements CaptainCommandJournal {
  final values=<String,PendingCaptainCommand>{};
  bool failWrite=false;
  @override
  Future<PendingCaptainCommand?> read(String actor)async=>values[actor];
  @override
  Future<void> write(String actor,PendingCaptainCommand value)async {
    if(failWrite)throw StateError('Storage unavailable');
    // Round-trip exactly what the encrypted store persists.
    values[actor]=PendingCaptainCommand.fromJson(jsonDecode(jsonEncode(value.toJson())) as Map<String,dynamic>);
  }
  @override
  Future<void> clear(String actor)async{values.remove(actor);}
}

Future<void> waitFor(WidgetTester tester,bool Function() ready) async{
  for(var i=0;i<100&&!ready();i++){
    await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
    await tester.pump(const Duration(milliseconds:20));
  }
  await tester.pumpAndSettle();expect(ready(),isTrue);
}

void main(){
  for(final status in ['assigned','completed']){
    testWidgets('captain restores $status from actual owner collection',(tester) async{
      await tester.binding.setSurfaceSize(const Size(390,844));
      addTearDown(()=>tester.binding.setSurfaceSize(null));
      final fixture=DispatchFixture();
      final trip=fixture.trip(status,status=='assigned'?2:5);
      var reads=0;
      final deps=AppDependencies(role:'captain',enableCashCycle:true,enableTripRecovery:true,
        cashConfirmationJournal:MemoryCashJournal(),captainCommandJournal:MemoryCommandJournal(),baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
        transport:MockClient((r)async{
          expect(r.method,'GET');
          expect(r.headers['authorization'],'Bearer access-token-verified');
          if(r.url.path=='/api/v1/trips'){
            return jsonResponse(TripPage(items:r.url.queryParameters['status']==status?[trip]:[]).toJson());
          }
          if(r.url.path=='/api/v1/trips/$tripId'){
            reads++;return jsonResponse(trip.toJson());
          }
          throw StateError('Unexpected request ${r.url.path}');
        }));
      addTearDown(deps.dispose);
      await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:deps));
      final target=status=='assigned'?'screen-3':'screen-7';
      for(var i=0;i<100&&find.byKey(ValueKey(target)).evaluate().isEmpty;i++){
        await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
        await tester.pump(const Duration(milliseconds:20));
      }
      await tester.pumpAndSettle();
      expect(find.byKey(ValueKey(target)),findsOneWidget);expect(reads,1);
      expect(tester.takeException(),isNull);
      await tester.pumpWidget(const SizedBox());
    });
  }

  testWidgets('cash attestation journal survives a committed lost response and clears only after owned receipt',
      (tester) async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=DispatchFixture(),journal=MemoryCashJournal();
    var networkLost=true;
    final keys=<String>[];
    AppDependencies create()=>AppDependencies(role:'captain',enableCashCycle:true,enableTripRecovery:true,
      cashConfirmationJournal:journal,captainCommandJournal:MemoryCommandJournal(),baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        expect(r.headers['authorization'],'Bearer access-token-verified');
        final trip=f.trip('completed',f.collected?6:5);
        if(r.url.path=='/api/v1/trips') {
          return jsonResponse(TripPage(items:r.url.queryParameters['status']=='completed'?[trip]:[]).toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId') {
          expect(r.method,'GET');return jsonResponse(trip.toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId/cash-confirmation') {
          expect(r.method,'POST');
          final pending=journal.values[actor];
          expect(pending,isNotNull);
          expect(r.headers['idempotency-key'],pending!.key);
          expect(r.headers['if-match'],'"5"');
          expect(pending.minorUnits,167500);
          keys.add(pending.key);f.collected=true;
          if(networkLost)return http.Response('lost reply',503);
          return jsonResponse(TripCashConfirmation(tripId:tripId,
            amount:const Money(minorUnits:167500,currency:'YER'),confirmedAt:f.now).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    final first=create();
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:first));
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-7')).evaluate().isNotEmpty);
    journal.failWrite=true;
    await tapKey(tester,'captain-07-fig-19:2140');
    expect(keys,isEmpty);expect(f.collected,isFalse);
    journal.failWrite=false;
    await tapKey(tester,'captain-07-fig-19:2140');
    expect(keys,hasLength(1));expect(f.collected,isTrue);
    expect(journal.values[actor],isNotNull);
    expect(find.byKey(const ValueKey('screen-7')),findsOneWidget);
    await tester.pumpWidget(const SizedBox());first.dispose();
    networkLost=false;
    final second=create();addTearDown(second.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:second));
    await waitFor(tester,()=>keys.length==2&&journal.values.isEmpty);
    expect(keys[0],keys[1]);
    expect(find.byKey(const ValueKey('screen-53')),findsOneWidget);
    expect(find.byKey(const ValueKey('screen-7')),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a captain who opens the home screen before the check of the last trip ends still gets the state',
      (tester) async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final slow=Completer<void>();
    var dutyReads=0;
    final deps=AppDependencies(role:'captain',enableCashCycle:true,enableTripRecovery:true,
      cashConfirmationJournal:MemoryCashJournal(),captainCommandJournal:MemoryCommandJournal(),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        if(r.url.path=='/api/v1/trips'){await slow.future;return jsonResponse(const TripPage(items:[]).toJson());}
        if(r.url.path=='/api/v1/captains/me'){
          dutyReads++;
          return jsonResponse(const Captain(id:actor,fullName:'كابتن فعلي',phone:'+967777123456',
            status:'approved',availability:'offline',version:8).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:deps));
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-53')).evaluate().isNotEmpty);
    await tapKey(tester,'captain-53-fig-32:2676');
    expect(find.byKey(const ValueKey('screen-1')),findsOneWidget);
    expect(dutyReads,0);
    slow.complete();
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-21')).evaluate().isNotEmpty);
    expect(dutyReads,1);
    expect(find.text('لن تصلك طلبات حتى تبدأ العمل'),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('server-side cancellation automatically releases original captain journey and refreshes availability',
      (tester) async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=DispatchFixture();
    var state='assigned',reads=0,dutyReads=0;
    Trip current()=>f.trip(state,state=='assigned'?2:3);
    final deps=AppDependencies(role:'captain',enableCashCycle:true,enableTripRecovery:true,
      tripPollInterval:const Duration(seconds:5),cashConfirmationJournal:MemoryCashJournal(),
      captainCommandJournal:MemoryCommandJournal(),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        expect(r.method,'GET');expect(r.headers['authorization'],'Bearer access-token-verified');
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(
          items:r.url.queryParameters['status']==state?[current()]:[]).toJson());
        if(r.url.path=='/api/v1/trips/$tripId'){reads++;return jsonResponse(current().toJson());}
        if(r.url.path=='/api/v1/captains/me'){
          dutyReads++;
          return jsonResponse(Captain(id:actor,fullName:'كابتن فعلي',phone:'+967777123456',
            status:'approved',availability:'offline',version:8).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:deps));
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-3')).evaluate().isNotEmpty);
    expect(reads,1);
    state='cancelled';
    await tester.pump(const Duration(seconds:5));
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-21')).evaluate().isNotEmpty);
    expect(reads,2);expect(dutyReads,greaterThanOrEqualTo(1));
    await tester.pump(const Duration(seconds:15));expect(reads,2);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  for(final kind in ['accept','reject','arrive','complete']) {
    testWidgets('restart replays exact captain $kind and verifies owned server state',(tester)async {
      await tester.binding.setSurfaceSize(const Size(390,844));
      addTearDown(()=>tester.binding.setSurfaceSize(null));
      final f=DispatchFixture(),journal=MemoryCommandJournal();
      final isOffer=['accept','reject'].contains(kind);
      final version=kind=='arrive'?2:kind=='complete'?4:3;
      final state=switch(kind){'accept'=>'assigned','arrive'=>'arrived','complete'=>'completed',_=>'assigned'};
      final revision=kind=='accept'?2:version+1;
      final target=switch(kind){'accept'=>3,'arrive'=>4,'complete'=>7,_=>53};
      const key='exact-persisted-captain-key';
      journal.values[actor]=PendingCaptainCommand(kind,isOffer?offerId:tripId,tripId,version,key,
        fareQuoteId:isOffer?null:f.quote.id,reason:kind=='reject'?'distance_too_far':null);
      int writes=0,reads=0;
      final deps=AppDependencies(role:'captain',enableCashCycle:true,enableTripRecovery:true,
        cashConfirmationJournal:MemoryCashJournal(),captainCommandJournal:journal,
        baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
        transport:MockClient((r)async {
          expect(r.headers['authorization'],'Bearer access-token-verified');
          if(r.method=='POST') {
            writes++;expect(journal.values[actor],isNotNull);
            expect(r.headers['idempotency-key'],key);expect(r.headers['if-match'],'"$version"');
            if(isOffer) {
              expect(r.url.path,'/api/v1/offers/$offerId/$kind');
              if(kind=='reject') {
                expect(jsonDecode(r.body),{'reasonCode':'distance_too_far'});
                return http.Response('',204);
              }
            } else {
              expect(r.url.path,'/api/v1/trips/$tripId/actions');
              expect(jsonDecode(r.body),TripAction(action:kind).toJson());
            }
            return jsonResponse(f.trip(state,revision).toJson());
          }
          if(r.url.path=='/api/v1/trips') {
            expect(kind,'reject');
            return jsonResponse(TripPage(items:[]).toJson());
          }
          if(r.url.path=='/api/v1/trips/$tripId'){
            reads++;return jsonResponse(f.trip(state,revision).toJson());
          }
          throw StateError('Unexpected request ${r.url.path}');
        }));
      addTearDown(deps.dispose);
      await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:deps));
      await waitFor(tester,()=>journal.values.isEmpty&&
        find.byKey(ValueKey('screen-$target')).evaluate().isNotEmpty);
      expect(writes,1);expect(reads,kind=='reject'?0:1);
      expect(tester.takeException(),isNull);
      await tester.pumpWidget(const SizedBox());
    });
  }

  testWidgets('start command survives process restart without storing code and uses same key on re-entry',(tester)async {
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=DispatchFixture(),journal=MemoryCommandJournal();
    var started=false,loseReply=true,committedFailure=false;
    final keys=<String>[];
    AppDependencies create()=>AppDependencies(role:'captain',enableCashCycle:true,enableTripRecovery:true,
      cashConfirmationJournal:MemoryCashJournal(),captainCommandJournal:journal,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        expect(r.headers['authorization'],'Bearer access-token-verified');
        final trip=f.trip(started?'inProgress':'arrived',started?4:3);
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(
          items:r.url.queryParameters['status']==trip.status?[trip]:[]).toJson());
        if(r.url.path=='/api/v1/trips/$tripId')return jsonResponse(trip.toJson());
        if(r.url.path=='/api/v1/trips/$tripId/actions'){
          final saved=journal.values[actor];
          expect(saved,isNotNull);expect(saved!.kind,'start');
          expect(saved.toJson().containsKey('code'),isFalse);
          expect(jsonEncode(saved.toJson()),isNot(contains('628194')));
          expect(r.headers['idempotency-key'],saved.key);
          expect(r.headers['if-match'],'"3"');
          final body=TripAction.fromJson(jsonDecode(r.body) as Map<String,dynamic>);
          expect(body.action,'start');keys.add(saved.key);
          if(loseReply) {
            // Lost reply without a successful state transition.
            committedFailure=true;
            return http.Response('lost',503);
          }
          if(committedFailure&&body.startCode!='628194') {
            return f.problem('idempotency_conflict','Different command payload',409);
          }
          expect(body.startCode,'628194');started=true;
          return jsonResponse(f.trip('inProgress',4).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    final first=create();
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:first));
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-4')).evaluate().isNotEmpty);
    await tapKey(tester,'captain-04-fig-19:2134');
    final input=find.byKey(const ValueKey('design-field-trip-start-input'));
    await tester.enterText(input,'628194');
    journal.failWrite=true;
    await tapKey(tester,'captain-05-fig-19:2136');
    expect(keys,isEmpty);
    journal.failWrite=false;
    await tapKey(tester,'captain-05-fig-19:2136');
    expect(keys,hasLength(1));expect(journal.values[actor],isNotNull);
    await tester.pumpWidget(const SizedBox());first.dispose();
    loseReply=false;
    final second=create();addTearDown(second.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:second));
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-5')).evaluate().isNotEmpty);
    expect(keys,hasLength(1));
    expect(tester.widget<TextField>(input).controller!.text,isEmpty);
    await tester.enterText(input,'111111');
    await tapKey(tester,'captain-05-fig-19:2136');
    expect(journal.values[actor],isNotNull);expect(started,isFalse);
    expect(tester.widget<TextField>(input).enabled,isTrue);
    await tester.enterText(input,'628194');
    await tapKey(tester,'captain-05-fig-19:2136');
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-6')).evaluate().isNotEmpty);
    expect(keys,hasLength(3));expect(keys.toSet(),hasLength(1));
    expect(journal.values,isEmpty);expect(started,isTrue);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('committed start is recovered from the newer owned trip without another code submission',(tester)async {
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=DispatchFixture(),journal=MemoryCommandJournal();
    journal.values[actor]=PendingCaptainCommand('start',tripId,tripId,3,
      'committed-start-command-key',fareQuoteId:f.quote.id);
    var reads=0;
    final deps=AppDependencies(role:'captain',enableCashCycle:true,enableTripRecovery:true,
      cashConfirmationJournal:MemoryCashJournal(),captainCommandJournal:journal,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        expect(r.method,'GET');
        expect(r.headers['authorization'],'Bearer access-token-verified');
        expect(r.url.path,'/api/v1/trips/$tripId');
        reads++;
        return jsonResponse(f.trip('inProgress',4).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,
      start:44,home:53,dependencies:deps));
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-6')).evaluate().isNotEmpty);
    expect(reads,1);expect(journal.values,isEmpty);
    expect(find.byKey(const ValueKey('design-field-trip-start-input')),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original C31 journals a no-show report and recovers the exact key after a lost reply',
      (tester)async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=DispatchFixture(),journal=MemoryCommandJournal();
    var reported=false,loseReply=true,uploads=0;
    final keys=<String>[];
    Trip actual()=>Trip.fromJson(f.trip(reported?'noShow':'arrived',reported?4:3).toJson()
      ..['arrivedAt']=f.now.toIso8601String()
      ..addAll(reported?{'cancellationReasonCode':'rider_no_show_reported'}:{}));
    AppDependencies create()=>AppDependencies(role:'captain',enableCashCycle:true,
      enableTripRecovery:true,enableReportedNoShow:true,captainCommandJournal:journal,
      cashConfirmationJournal:MemoryCashJournal(),captainLocationSource:(FakeGps()..permitted=true),
      captainLocationPolicy:CaptainLocationPolicy(interval:const Duration(seconds:5),
        maximumAge:const Duration(seconds:15),maximumAccuracyMeters:10),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        expect(r.headers['authorization'],'Bearer access-token-verified');
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(items:
          !reported&&r.url.queryParameters['status']=='arrived'?[actual()]:[]).toJson());
        if(r.url.path=='/api/v1/trips/$tripId')return jsonResponse(actual().toJson());
        if(r.url.path=='/api/v1/captains/me/location'){
          expect(r.method,'POST');uploads++;
          return http.Response('',204);
        }
        if(r.url.path=='/api/v1/trips/$tripId/actions'){
          expect(r.method,'POST');
          expect(jsonDecode(r.body),{'action':'noShow'});
          expect(r.headers['if-match'],'"3"');
          final pending=journal.values[actor]!;
          expect(pending.kind,'noShow');expect(pending.version,3);
          expect(r.headers['idempotency-key'],pending.key);
          keys.add(pending.key);reported=true;
          if(loseReply)return http.Response('lost reply',503);
          return jsonResponse(actual().toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    final first=create();
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,
      start:44,home:53,dependencies:first));
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-4')).evaluate().isNotEmpty);
    await tapKey(tester,'captain-04-fig-32:2698');
    expect(find.byKey(const ValueKey('screen-31')),findsOneWidget);
    expect(find.text('دون رسوم'),findsOneWidget);
    expect(find.text('05:00'),findsNothing);expect(keys,isEmpty);
    await tapKey(tester,'captain-31-fig-32:2700');
    expect(uploads,greaterThan(0));expect(keys,hasLength(1));
    expect(journal.values[actor]?.kind,'noShow');
    expect(find.byKey(const ValueKey('screen-31')),findsOneWidget);
    await tester.pumpWidget(const SizedBox());first.dispose();
    loseReply=false;
    final second=create();addTearDown(second.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,
      start:44,home:53,dependencies:second));
    await waitFor(tester,()=>keys.length==2&&journal.values.isEmpty);
    expect(keys[0],keys[1]);expect(find.byKey(const ValueKey('screen-31')),findsNothing);
    expect(find.byKey(const ValueKey('screen-4')),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('former captain hides released trip and reconciles actual duty before leaving original journey',
      (tester)async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=DispatchFixture();
    final assigned=f.trip('assigned',2);
    var released=false,busyDuty=true,reads=0,dutyReads=0,collectionReads=0;
    final deps=AppDependencies(role:'captain',enableCashCycle:true,enableTripRecovery:true,
      tripPollInterval:const Duration(seconds:5),cashConfirmationJournal:MemoryCashJournal(),
      captainCommandJournal:MemoryCommandJournal(),baseUri:Uri.parse('https://api.test'),
      vault:MemoryVault()..value=session(),transport:MockClient((r)async{
        expect(r.method,'GET');expect(r.headers['authorization'],'Bearer access-token-verified');
        if(r.url.path=='/api/v1/trips'){
          collectionReads++;
          return jsonResponse(TripPage(items:!released&&r.url.queryParameters['status']=='assigned'?[assigned]:[]).toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId'){
          reads++;
          if(!released)return jsonResponse(assigned.toJson());
          return http.Response(jsonEncode(const Problem(typeValue:'https://api.test/errors/not_found',
            title:'غير موجود',status:404,code:'not_found',traceId:'test').toJson()),404,
            headers:{'content-type':'application/problem+json; charset=utf-8'});
        }
        if(r.url.path=='/api/v1/captains/me'){
          dutyReads++;
          return jsonResponse(Captain(id:actor,fullName:'كابتن فعلي',phone:'+967777123456',
            status:'approved',availability:busyDuty?'busy':'offline',version:8).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,
      start:44,home:53,dependencies:deps));
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-3')).evaluate().isNotEmpty);
    expect(reads,1);
    final previousScans=collectionReads;
    released=true;
    await tester.pump(const Duration(seconds:5));
    await waitFor(tester,()=>dutyReads>=1);
    expect(find.byKey(const ValueKey('screen-3')),findsOneWidget);
    expect(find.byKey(const ValueKey('captain-03-fig-19:2132')),findsNothing);
    expect(collectionReads,greaterThan(previousScans));
    busyDuty=false;
    // Drive fake time and flush asynchronous HTTP responses between serial polls.
    for(var attempt=0;attempt<100&&find.byKey(const ValueKey('screen-21')).evaluate().isEmpty;attempt++){
      await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
      await tester.pump(const Duration(milliseconds:200));
    }
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('screen-21')),findsOneWidget,reason:'reads=$reads duty=$dutyReads collection=$collectionReads');
    expect(reads,greaterThanOrEqualTo(3));expect(dutyReads,greaterThanOrEqualTo(2));
    expect(find.byKey(const ValueKey('screen-3')),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a command waits for a scheduled read that began while its position was found, and is sent once', (tester) async {
    await tester.binding.setSurfaceSize(const Size(390, 844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    final f = DispatchFixture(), gps = FakeGps()..permitted = true, held = Completer<void>();
    var status = 'assigned', hold = false, waiting = false, commands = 0;
    final deps = AppDependencies(
      role: 'captain',
      enableCashCycle: true,
      enableTripRecovery: true,
      tripPollInterval: const Duration(seconds: 5),
      cashConfirmationJournal: MemoryCashJournal(),
      captainCommandJournal: MemoryCommandJournal(),
      captainLocationSource: gps,
      captainLocationPolicy: CaptainLocationPolicy(
        interval: const Duration(seconds: 5),
        maximumAge: const Duration(seconds: 15),
        maximumAccuracyMeters: 10,
      ),
      baseUri: Uri.parse('https://api.test'),
      vault: MemoryVault()..value = session(),
      transport: MockClient((r) async {
        if (r.url.path == '/api/v1/captains/me/location') return http.Response('', 204);
        final trip = f.trip(status, status == 'assigned' ? 2 : 3);
        if (r.url.path == '/api/v1/trips') {
          return jsonResponse(TripPage(items: r.url.queryParameters['status'] == status ? [trip] : []).toJson());
        }
        if (r.method == 'POST' && r.url.path == '/api/v1/trips/$tripId/actions') {
          commands++;
          status = 'arrived';
          return jsonResponse(f.trip('arrived', 3).toJson());
        }
        if (r.url.path == '/api/v1/trips/$tripId') {
          if (hold && !held.isCompleted) {
            waiting = true;
            await held.future;
          }
          return jsonResponse(trip.toJson());
        }
        throw StateError('Unexpected request ${r.method} ${r.url.path}');
      }),
    );
    addTearDown(deps.dispose);
    await tester.pumpWidget(
      NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: 53, dependencies: deps),
    );
    await waitFor(tester, () => find.byKey(const ValueKey('screen-3')).evaluate().isNotEmpty);
    await tester.pumpAndSettle();
    final position = gps.deferred = Completer<LocationUpdate>(), before = gps.reads;
    for (var i = 0; i < 2; i++) {
      await tester.tap(find.byKey(const ValueKey('captain-03-fig-19:2132')));
      await tester.pump(const Duration(milliseconds: 100));
    }
    await waitFor(tester, () => gps.reads > before);
    hold = true;
    await tester.pump(const Duration(seconds: 5));
    await waitFor(tester, () => waiting);
    gps.deferred = null;
    position.complete(gps.observation());
    await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 100)));
    await tester.pump(const Duration(milliseconds: 100));
    expect(find.text('تعذر تأكيد العملية'), findsNothing);
    expect(commands, 0);
    held.complete();
    await waitFor(tester, () => find.byKey(const ValueKey('screen-4')).evaluate().isNotEmpty);
    expect(commands, 1);
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
