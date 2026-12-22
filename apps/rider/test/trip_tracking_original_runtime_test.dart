import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,session,jsonResponse;
import 'cancellation_receipt_original_runtime_test.dart' show CashFixture,tripId;
import 'trip_recovery_original_runtime_test.dart' show MemoryJournal,MemoryCancellationJournal,untilScreen;

void main(){
  testWidgets('original assigned rider reads scoped fresh location and matching road route; stale/error data disappears',
      (tester)async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=CashFixture();
    final json=f.trip('completed',5).toJson()
      ..['status']='assigned'..['version']=2
      ..remove('completedAt')..remove('finalFare');
    final trip=Trip.fromJson(json);
    const captainPoint=GeoPoint(latitude:15.341,longitude:44.211);
    var locations=0,routes=0,fail=false,wrongVersion=false;
    final deps=AppDependencies(role:'rider',enableCashCycle:true,enableTripRecovery:true,
      enableTripTracking:true,tripPollInterval:const Duration(seconds:5),
      bookingJournal:MemoryJournal(),cancellationJournal:MemoryCancellationJournal(),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        expect(r.method,'GET');expect(r.headers['authorization'],'Bearer access-token-verified');
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(
          items:r.url.queryParameters['status']=='assigned'?[trip]:[]).toJson());
        if(r.url.path=='/api/v1/trips/$tripId')return jsonResponse(trip.toJson());
        if(r.url.path=='/api/v1/trips/$tripId/location'){
          locations++;
          if(fail)return http.Response('unavailable',409);
          final now=DateTime.now().toUtc();
          return jsonResponse(LocationUpdate(point:captainPoint,recordedAt:now,
            accuracyMeters:5,sequence:now.millisecondsSinceEpoch).toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId/route'){
          routes++;
          final now=DateTime.now().toUtc();
          return jsonResponse(TripRoute(tripId:tripId,
            route:RouteGeometry(points:[captainPoint,trip.pickup.point],distanceMeters:1370,
              durationSeconds:125,calculatedAt:now),
            remainingDistanceMeters:1370,remainingSeconds:125,version:wrongVersion?3:2).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await untilScreen(tester,33);
    Future<void> settleUntil(bool Function() condition)async {
      for(var i=0;i<80&&!condition();i++){
        await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
        // Polling is one-shot and schedules only after the prior async
        // transport completes. Advance fake time incrementally rather
        // than assume its deadline is relative to the previous pump.
        await tester.pump(const Duration(milliseconds:100));
      }
      await tester.pumpAndSettle();expect(condition(),isTrue,
        reason:'tracking requests: location=$locations, route=$routes');
    }
    await settleUntil(()=>find.text('3 دقائق').evaluate().isNotEmpty);
    expect(locations,1);expect(routes,1);
    expect(find.text('خريطة غير حية'),findsOneWidget);
    expect(find.byWidgetPredicate((w)=>w is Tooltip&&
      w.message?.contains('15.341000, 44.211000')==true),findsOneWidget);
    wrongVersion=true;
    await tester.pump(const Duration(seconds:5));
    await settleUntil(()=>routes>=2&&find.text('الموقع أو المسار غير متاح').evaluate().isNotEmpty);
    expect(find.text('3 دقائق'),findsNothing);
    wrongVersion=false;fail=true;
    await tester.pump(const Duration(seconds:5));
    await settleUntil(()=>locations>=3);
    expect(find.text('3 دقائق'),findsNothing);
    final before=locations;
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
    await tester.pump(const Duration(seconds:20));expect(locations,before);
    expect(find.byWidgetPredicate((w)=>w is Tooltip&&
      w.message?.contains('15.341000, 44.211000')==true),findsNothing);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pumpWidget(const SizedBox());
    expect(tester.takeException(),isNull);
  });

  testWidgets('an outage opens original 46 over the running trip, and it closes by itself',(tester)async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final started=DateTime.now();
    var ahead=Duration.zero;
    appClock=Clock(()=>started.add(ahead));
    addTearDown(()=>appClock=const Clock());
    final f=CashFixture();
    final json=f.trip('completed',5).toJson()
      ..['status']='assigned'..['version']=2
      ..remove('completedAt')..remove('finalFare');
    final trip=Trip.fromJson(json);
    var offline=false,lost=0;
    final deps=AppDependencies(role:'rider',enableCashCycle:true,enableTripRecovery:true,
      tripPollInterval:const Duration(seconds:5),
      bookingJournal:MemoryJournal(),cancellationJournal:MemoryCancellationJournal(),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        if(offline){lost++;throw http.ClientException('no network');}
        if(r.url.path=='/api/v1/health')return jsonResponse(const {'status':'healthy'});
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(
          items:r.url.queryParameters['status']=='assigned'?[trip]:[]).toJson());
        if(r.url.path=='/api/v1/trips/$tripId')return jsonResponse(trip.toJson());
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await untilScreen(tester,33);
    Future<void> until(bool Function() ready)async{
      for(var i=0;i<60&&!ready();i++){
        ahead+=const Duration(seconds:1);
        await tester.pump(const Duration(seconds:1));
        await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:10)));
      }
      await tester.pumpAndSettle();expect(ready(),isTrue);
    }
    bool shows(int screen)=>find.byKey(ValueKey('screen-$screen')).evaluate().isNotEmpty;
    offline=true;
    // One lost request is not an outage.
    await until(()=>lost>=1);expect(shows(46),isFalse);
    await until(()=>shows(46));expect(lost,greaterThanOrEqualTo(3));
    // Closed by hand, it does not come back while the same outage lasts.
    await tester.tap(find.byKey(const ValueKey('rider-46-fig-32:2584')));await tester.pumpAndSettle();
    final before=lost;
    await until(()=>lost>=before+2);expect(shows(46),isFalse);
    offline=false;await until(()=>!deps.connection.lost);
    offline=true;await until(()=>shows(46));
    offline=false;await until(()=>!shows(46));
    expect(shows(33),isTrue);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
