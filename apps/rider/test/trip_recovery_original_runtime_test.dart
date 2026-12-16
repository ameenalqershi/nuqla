import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,actor,session,jsonResponse,address,tapKey;
import 'cancellation_receipt_original_runtime_test.dart' show CashFixture,pickup,method,economy,taxi,family,tripId,cancelId;

final class MemoryJournal implements BookingJournal {
  final values=<String,PendingBooking>{};
  @override
  Future<PendingBooking?> read(String actor) async=>values[actor];
  @override
  Future<void> write(String actor,PendingBooking value) async{values[actor]=value;}
  @override
  Future<void> clear(String actor) async{values.remove(actor);}
}

final class MemoryCancellationJournal implements CancellationJournal {
  final values=<String,PendingCancellation>{};
  bool failWrite=false;
  @override
  Future<PendingCancellation?> read(String actor) async=>values[actor];
  @override
  Future<void> write(String actor,PendingCancellation value) async {
    if(failWrite)throw StateError('Storage unavailable');
    values[actor]=value;
  }
  @override
  Future<void> clear(String actor) async{values.remove(actor);}
}

Future<void> untilScreen(WidgetTester tester,int number) async {
  for(var i=0;i<100&&find.byKey(ValueKey('screen-$number')).evaluate().isEmpty;i++){
    await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
    await tester.pump(const Duration(milliseconds:20));
  }
  await tester.pumpAndSettle();
  expect(find.byKey(ValueKey('screen-$number')),findsOneWidget);
}

CancellationQuote cancellationQuote(CashFixture f,{bool expired=false})=>CancellationQuote(
  tripId:tripId,reasonCode:'changed',fee:const Money(minorUnits:0,currency:'YER'),
  currency:'YER',canCancel:true,expiresAt:f.now.add(Duration(minutes:expired?-1:2)),
  tripVersion:1,id:cancelId);

void main(){
  for(final replay in [false,true]){
    testWidgets('restores original rider trip, pending booking replay=$replay',(tester) async{
      await tester.binding.setSurfaceSize(const Size(390,844));
      addTearDown(()=>tester.binding.setSurfaceSize(null));
      final f=CashFixture(),journal=MemoryJournal();
      final request=BookingRequest(quoteId:f.quote.id,paymentMethodId:method.id,
        pickup:pickup,destination:address);
      const key='persisted-exact-booking-key';
      if(replay)journal.values[actor]=PendingBooking(request,key);
      var writes=0,reads=0;
      final deps=AppDependencies(role:'rider',enableCashCycle:true,enableTripRecovery:true,
        bookingJournal:journal,cancellationJournal:MemoryCancellationJournal(),baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
        riderFareQualification:RiderFareQualification(economyCategoryId:economy,taxiCategoryId:taxi,
          familyCategoryId:family,confirmedPickup:(_) async=>pickup),
        transport:MockClient((r)async{
          expect(r.headers['authorization'],'Bearer access-token-verified');
          if(r.url.path=='/api/v1/me/places')return jsonResponse({'items':[]});
          if(r.url.path=='/api/v1/trips'){
            if(r.method=='POST'){
              expect(replay,isTrue);expect(r.headers['idempotency-key'],key);
              expect(jsonDecode(r.body),request.toJson());writes++;
              return jsonResponse(f.trip('searching',1).toJson());
            }
            return jsonResponse(TripPage(items:r.url.queryParameters['status']=='searching'?[f.trip('searching',1)]:[]).toJson());
          }
          if(r.url.path=='/api/v1/trips/$tripId'){
            reads++;return jsonResponse(f.trip('searching',1).toJson());
          }
          throw StateError('Unexpected request ${r.url.path}');
        }));
      addTearDown(deps.dispose);
      await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
      for(var i=0;i<100&&find.byKey(const ValueKey('screen-32')).evaluate().isEmpty;i++){
        await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
        await tester.pump(const Duration(milliseconds:20));
      }
      await tester.pumpAndSettle();
      expect(find.byKey(const ValueKey('screen-32')),findsOneWidget);
      expect(writes,replay?1:0);expect(reads,1);expect(journal.values,isEmpty);
      expect(tester.takeException(),isNull);
      await tester.pumpWidget(const SizedBox());
    });
  }

  testWidgets('confirmed cancellation is written before transmission and exact expired command resumes after restart',
      (tester) async {
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=CashFixture(),journal=MemoryJournal(),cancellations=MemoryCancellationJournal();
    var sent=0;
    var committed=false;
    var networkLost=true;
    final keys=<String>[],bodies=<String>[];
    AppDependencies create()=>AppDependencies(role:'rider',enableCashCycle:true,enableTripRecovery:true,
      bookingJournal:journal,cancellationJournal:cancellations,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      riderFareQualification:RiderFareQualification(economyCategoryId:economy,taxiCategoryId:taxi,
        familyCategoryId:family,confirmedPickup:(_) async=>pickup,
        cancellationReasons:const {'changed':'تغيرت خطتي'}),
      transport:MockClient((r)async {
        expect(r.headers['authorization'],'Bearer access-token-verified');
        if(r.url.path=='/api/v1/me/places')return jsonResponse({'items':[]});
        if(r.url.path=='/api/v1/trips'&&r.method=='GET') {
          return jsonResponse(TripPage(items:!committed&&r.url.queryParameters['status']=='searching'
              ?[f.trip('searching',1)]:[]).toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId/cancellation-quote') {
          expect(r.method,'POST');return jsonResponse(cancellationQuote(f).toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId/actions') {
          expect(r.method,'POST');
          final pending=cancellations.values[actor];
          expect(pending,isNotNull);
          expect(r.headers['if-match'],'"1"');
          expect(r.headers['idempotency-key'],pending!.key);
          expect(jsonDecode(r.body),TripAction(action:'cancel',reasonCode:'changed',
            cancellationQuoteId:cancelId).toJson());
          sent++;keys.add(pending.key);bodies.add(r.body);
          committed=true;
          if(networkLost)return http.Response('lost response',503);
          return jsonResponse(f.trip('cancelled',2).toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId') {
          expect(r.method,'GET');
          return jsonResponse(f.trip(committed?'cancelled':'searching',committed?2:1).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    final first=create();
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:first));
    await untilScreen(tester,32);
    await tapKey(tester,'rider-32-fig-19:2078');
    await tapKey(tester,'design-field-cancellation-reason');
    await tester.runAsync(()async {
      await tester.tap(find.text('تغيرت خطتي'));await tester.pump();
      await tester.pump(const Duration(milliseconds:350));
      await Future<void>.delayed(const Duration(milliseconds:100));
    });
    await tester.pumpAndSettle();
    expect(find.text('0.00 ر.ي'),findsOneWidget);
    cancellations.failWrite=true;
    await tapKey(tester,'rider-38-fig-32:2562');
    expect(sent,0);
    cancellations.failWrite=false;
    await tapKey(tester,'rider-38-fig-32:2562');
    expect(sent,1);expect(committed,isTrue);
    expect(find.byKey(const ValueKey('screen-38')),findsOneWidget);
    final previous=cancellations.values[actor]!;
    // Simulate time passing across the restart. The original quote ID,
    // version and request key are unchanged; expiry is not sent in the body.
    cancellations.values[actor]=PendingCancellation(cancellationQuote(f,expired:true),
      previous.fareQuoteId,previous.key);
    await tester.pumpWidget(const SizedBox());first.dispose();
    networkLost=false;
    final second=create();addTearDown(second.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:second));
    await untilScreen(tester,50);
    expect(sent,2);expect(keys[0],keys[1]);expect(bodies[0],bodies[1]);
    expect(cancellations.values,isEmpty);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('obsolete cancellation reconciles server revision rather than fabricating cancellation',
      (tester) async {
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=CashFixture(),journal=MemoryJournal(),cancellations=MemoryCancellationJournal();
    cancellations.values[actor]=PendingCancellation(cancellationQuote(f,expired:true),
      f.quote.id,'persisted-cancellation-key');
    var writes=0,reads=0;
    final deps=AppDependencies(role:'rider',enableCashCycle:true,enableTripRecovery:true,
      bookingJournal:journal,cancellationJournal:cancellations,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async {
        if(r.url.path=='/api/v1/me/places')return jsonResponse({'items':[]});
        if(r.url.path=='/api/v1/trips/$tripId/actions') {
          writes++;expect(r.headers['idempotency-key'],'persisted-cancellation-key');
          return http.Response('stale',412);
        }
        if(r.url.path=='/api/v1/trips/$tripId') {
          reads++;return jsonResponse(f.trip('completed',5).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await untilScreen(tester,9);
    expect(writes,1);expect(reads,1);expect(cancellations.values,isEmpty);
    expect(find.byKey(const ValueKey('screen-50')),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('foreground rider polling advances only by server state and suspends while backgrounded',
      (tester) async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=CashFixture();
    var state='searching',reads=0;
    Trip current(){
      if(state=='assigned') {
        final json=f.trip('completed',5).toJson()
          ..['status']='assigned'..['version']=2
          ..remove('completedAt')..remove('finalFare');
        return Trip.fromJson(json);
      }
      return f.trip(state,state=='searching'?1:3);
    }
    final deps=AppDependencies(role:'rider',enableCashCycle:true,enableTripRecovery:true,
      tripPollInterval:const Duration(seconds:5),bookingJournal:MemoryJournal(),
      cancellationJournal:MemoryCancellationJournal(),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        expect(r.method,'GET');expect(r.headers['authorization'],'Bearer access-token-verified');
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(
          items:r.url.queryParameters['status']==state?[current()]:[]).toJson());
        if(r.url.path=='/api/v1/trips/$tripId'){reads++;return jsonResponse(current().toJson());}
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await untilScreen(tester,32);expect(reads,1);
    state='assigned';
    await tester.pump(const Duration(seconds:5));
    await untilScreen(tester,33);expect(reads,2);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
    state='cancelled';
    await tester.pump(const Duration(seconds:20));expect(reads,2);
    expect(find.byKey(const ValueKey('screen-33')),findsOneWidget);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    expect(tester.binding.lifecycleState,AppLifecycleState.resumed);
    // Drive the resumed frame and its subsequent asynchronous read,
    // not a background timer. Diagnose transport and navigation separately.
    await tester.pump();
    await tester.pump(const Duration(milliseconds:20));
    for(var i=0;i<120&&reads<3;i++){
      await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
      await tester.pump(const Duration(milliseconds:50));
    }
    expect(reads,3,reason:'The resumed visible journey must query its owned trip');
    await untilScreen(tester,50);expect(reads,3);
    await tester.pump(const Duration(seconds:15));expect(reads,3);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
