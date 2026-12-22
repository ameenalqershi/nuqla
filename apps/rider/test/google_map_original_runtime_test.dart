import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_app/src/device_location/google_trip_map.dart';
import 'package:nuqla_app/src/maps/street_map.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,session,jsonResponse;
import 'cancellation_receipt_original_runtime_test.dart' show CashFixture,tripId;
import 'trip_recovery_original_runtime_test.dart' show MemoryJournal,MemoryCancellationJournal,untilScreen;

void main(){
  test('native map frame preserves all supplied road points and expires without a coordinate fallback',(){
    final now=DateTime.now().toUtc();
    const start=GeoPoint(latitude:15.34,longitude:44.21);
    const middle=GeoPoint(latitude:15.342,longitude:44.213);
    const end=GeoPoint(latitude:15.35,longitude:44.22);
    final points=[start,middle,end];
    final frame=TripMapFrame(tripId:tripId,version:2,points:points,captain:start,target:end,
      top:140,bottom:40,expiresAt:now.add(const Duration(seconds:20)));
    points.clear();
    expect(frame.fresh,isTrue);
    expect(frame.toNative(),{
      'points':[[15.34,44.21],[15.342,44.213],[15.35,44.22]],
      'captain':[15.34,44.21],'target':[15.35,44.22],
      'top':140,'bottom':40,'expiresAt':frame.expiresAt.millisecondsSinceEpoch,
    });
    expect(()=>TripMapFrame(tripId:tripId,version:2,points:[start,start],captain:start,target:end,
      top:140,bottom:40,expiresAt:now),throwsFormatException);
    final expired=TripMapFrame(tripId:tripId,version:2,points:[start,end],captain:start,target:end,
      top:140,bottom:40,expiresAt:now.subtract(const Duration(seconds:1)));
    expect(expired.fresh,isFalse);
  });
  testWidgets('original R33 retains controls and supplies only current verified map frames',
      (tester)async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=CashFixture();
    final json=f.trip('completed',5).toJson()
      ..['status']='assigned'..['version']=2
      ..remove('completedAt')..remove('finalFare');
    final trip=Trip.fromJson(json);
    const start=GeoPoint(latitude:15.341,longitude:44.211);
    const middle=GeoPoint(latitude:15.342,longitude:44.212);
    TripMapFrame? latest;
    var routeCalls=0,fail=false;
    final deps=AppDependencies(role:'rider',enableCashCycle:true,enableTripRecovery:true,
      enableTripTracking:true,enableGoogleTripMap:true,tripPollInterval:const Duration(seconds:5),
      bookingJournal:MemoryJournal(),cancellationJournal:MemoryCancellationJournal(),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      tripMapBuilder:(frame){
        latest=frame;
        return const SizedBox.expand(key:ValueKey('verified-native-map-slot'));
      },
      transport:MockClient((r)async{
        expect(r.method,'GET');expect(r.headers['authorization'],'Bearer access-token-verified');
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(
          items:r.url.queryParameters['status']=='assigned'?[trip]:[]).toJson());
        if(r.url.path=='/api/v1/trips/$tripId')return jsonResponse(trip.toJson());
        if(r.url.path=='/api/v1/trips/$tripId/location'){
          final now=DateTime.now().toUtc();
          return jsonResponse(LocationUpdate(point:start,recordedAt:now,
            accuracyMeters:5,sequence:now.millisecondsSinceEpoch).toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId/route'){
          routeCalls++;
          if(fail)return http.Response('unavailable',409);
          final now=DateTime.now().toUtc();
          return jsonResponse(TripRoute(tripId:tripId,
            route:RouteGeometry(points:[start,middle,trip.pickup.point],distanceMeters:1370,
              durationSeconds:125,calculatedAt:now),
            remainingDistanceMeters:1370,remainingSeconds:125,version:2).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await untilScreen(tester,33);
    Future<void> waitFor(bool Function() condition)async{
      for(var i=0;i<130&&!condition();i++){
        await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
        await tester.pump(const Duration(milliseconds:100));
      }
      await tester.pumpAndSettle();expect(condition(),isTrue,reason:'route calls=$routeCalls');
    }
    final slot=find.byKey(const ValueKey('verified-native-map-slot'));
    await waitFor(()=>slot.evaluate().isNotEmpty);
    expect(latest!.tripId,tripId);expect(latest!.version,2);
    expect(latest!.points.map((p)=>p.toJson()).toList(),
      [start.toJson(),middle.toJson(),trip.pickup.point.toJson()]);
    expect(latest!.target.toJson(),trip.pickup.point.toJson());
    expect(tester.getSize(slot),const Size(390,530));
    expect(find.byKey(const ValueKey('rider-33-fig-19:2082')),findsOneWidget);
    expect(find.text('3 دقائق'),findsOneWidget);
    fail=true;
    await waitFor(()=>routeCalls>=2&&slot.evaluate().isEmpty);
    expect(find.text('3 دقائق'),findsNothing);
    expect(find.text('الموقع أو المسار غير متاح'),findsWidgets);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
    await tester.pump();
    final before=routeCalls;
    await tester.pump(const Duration(seconds:20));
    expect(routeCalls,before);expect(slot,findsNothing);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pumpWidget(const SizedBox());
    expect(tester.takeException(),isNull);
  });
  testWidgets('without a key the same trip is drawn on the streets, from its first moment to its verified road',
      (tester)async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final trip=Trip.fromJson(CashFixture().trip('completed',5).toJson()
      ..['status']='assigned'..['version']=2..remove('completedAt')..remove('finalFare'));
    var route=false;
    final deps=AppDependencies(role:'rider',streetMap:true,enableCashCycle:true,enableTripRecovery:true,
      enableTripTracking:true,tripPollInterval:const Duration(seconds:5),
      bookingJournal:MemoryJournal(),cancellationJournal:MemoryCancellationJournal(),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        final now=DateTime.now().toUtc();
        const start=GeoPoint(latitude:15.341,longitude:44.211);
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(
          items:r.url.queryParameters['status']=='assigned'?[trip]:[]).toJson());
        if(r.url.path=='/api/v1/trips/$tripId')return jsonResponse(trip.toJson());
        if(!route)return http.Response('unavailable',409);
        if(r.url.path.endsWith('/location'))return jsonResponse(LocationUpdate(point:start,recordedAt:now,
          accuracyMeters:5,sequence:now.millisecondsSinceEpoch).toJson());
        return jsonResponse(TripRoute(tripId:tripId,route:RouteGeometry(points:[start,trip.pickup.point],
          distanceMeters:1370,durationSeconds:125,calculatedAt:now),
          remainingDistanceMeters:1370,remainingSeconds:125,version:2).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    Future<StreetMap> mapWhere(bool Function(StreetMap) condition)async{
      final maps=find.byType(StreetMap);
      for(var i=0;i<130;i++){
        await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
        await tester.pump(const Duration(milliseconds:100));
        if(maps.evaluate().isNotEmpty&&condition(tester.widget<StreetMap>(maps.last)))return tester.widget<StreetMap>(maps.last);
      }
      throw StateError('The street map did not come');
    }
    await untilScreen(tester,33);
    final waiting=await mapWhere((m)=>m.note!=null);
    expect(waiting.note,'بانتظار موقع السيارة');
    expect(waiting.scene.pickup!.toJson(),trip.pickup.point.toJson());
    expect(waiting.scene.car,isNull,reason:'no car is drawn where nobody measured one');
    expect(waiting.scene.route,isEmpty);
    route=true;
    final moving=await mapWhere((m)=>m.scene.car!=null);
    expect(moving.note,isNull);
    expect(moving.scene.pickup!.toJson(),trip.pickup.point.toJson());
    expect(moving.scene.destination,isNull,reason:'the captain drives to the rider first');
    expect(moving.scene.route,hasLength(2));
    expect(tester.getSize(find.byType(StreetMap).last),const Size(390,530));
    await tester.pumpWidget(const SizedBox());
    expect(tester.takeException(),isNull);
  });
}
