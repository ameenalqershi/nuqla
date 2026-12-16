import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,actor,session,jsonResponse,tapKey;
import 'dispatch_original_runtime_test.dart' show DispatchFixture,tripId;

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
        cashConfirmationJournal:MemoryCashJournal(),baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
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
      cashConfirmationJournal:journal,baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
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
}
