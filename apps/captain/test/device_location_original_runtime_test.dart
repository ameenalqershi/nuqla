import 'dart:async';
import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_app/src/device_location/captain_location_publisher.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,actor,session,jsonResponse,tapKey;

final class FakeGps implements DeviceLocationSource {
  bool permitted=false;
  int permissionCalls=0,reads=0,cancels=0;
  final origin=DateTime.now().toUtc().subtract(const Duration(seconds:2));
  double accuracy=5;
  bool stale=false;
  /// How far a test has moved the app's clock.
  Duration ahead=Duration.zero;
  Completer<LocationUpdate>? deferred;
  @override
  Future<bool> authorize() async {permissionCalls++;return permitted;}
  LocationUpdate observation() {
    final time=stale?origin.subtract(const Duration(minutes:2)):origin.add(ahead+Duration(milliseconds:reads));
    final recorded=DateTime.fromMillisecondsSinceEpoch(time.millisecondsSinceEpoch,isUtc:true);
    return LocationUpdate(point:const GeoPoint(latitude:15.34,longitude:44.21),recordedAt:recorded,
        accuracyMeters:accuracy,sequence:recorded.millisecondsSinceEpoch);
  }
  @override
  Future<LocationUpdate> read() async {
    reads++;
    final waiting=deferred;
    if(waiting!=null)return await waiting.future;
    return observation();
  }
  @override
  Future<void> cancel() async {cancels++;}
}

final class FakeTripGps extends FakeGps implements BackgroundTripLocationSource {
  int starts=0,stops=0;
  bool running=false,allowStart=true;
  DateTime? expiry;
  @override
  Future<bool> startTripTracking(DateTime expiresAt)async {
    starts++;expiry=expiresAt;running=allowStart;return running;
  }
  @override
  Future<bool> tripTrackingActive()async=>running;
  @override
  Future<void> stopTripTracking()async{stops++;running=false;}
}

CaptainLocationPolicy get policy=>CaptainLocationPolicy(interval:const Duration(seconds:5),
    maximumAge:const Duration(seconds:15),maximumAccuracyMeters:10);

void main() {
  testWidgets('native channel preserves the GPS timestamp, accuracy and optional heading/speed',
      (tester) async {
    final calls=<String>[];
    final messenger=TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
    messenger.setMockMethodCallHandler(AndroidDeviceLocationSource.channel,(call) async {
      calls.add(call.method);
      if(call.method=='authorize')return true;
      if(call.method=='read')return <String,dynamic>{'latitude':15.34,'longitude':44.21,
        'timeMillis':1780000000000,'accuracy':4.5,'bearing':22.0,'speed':3.0};
      return null;
    });
    addTearDown(()=>messenger.setMockMethodCallHandler(AndroidDeviceLocationSource.channel,null));
    const source=AndroidDeviceLocationSource();
    expect(await source.authorize(),isTrue);
    final fix=await source.read();
    expect(fix.sequence,1780000000000);
    expect(fix.recordedAt.millisecondsSinceEpoch,fix.sequence);
    expect(fix.accuracyMeters,4.5);expect(fix.headingDegrees,22);
    expect(fix.speedMetersPerSecond,3);
    await source.cancel();expect(calls,['authorize','read','cancel']);
  });

  testWidgets('foreground GPS requires consent, rejects invalid samples, holds writes and fences late callbacks',
      (tester) async {
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final vault=MemoryVault()..value=session();
    final gps=FakeGps();
    final sent=<LocationUpdate>[];
    final deps=AppDependencies(role:'captain',baseUri:Uri.parse('https://api.test'),vault:vault,
      transport:MockClient((r) async {
        expect(r.url.path,'/api/v1/captains/me/location');
        expect(r.headers['authorization'],'Bearer access-token-verified');
        sent.add(LocationUpdate.fromJson(jsonDecode(r.body) as Map<String,dynamic>));
        return http.Response('',204);
      }));
    await tester.runAsync(()=>deps.auth.restore());
    final publisher=CaptainLocationPublisher((bound,fix) async {
      expect(bound.actorId,actor);sent.add(fix);
    },deps.auth,gps,policy);
    addTearDown((){publisher.dispose();deps.dispose();});
    publisher.require(true);
    await tester.pump(const Duration(seconds:6));
    expect(gps.reads,0);expect(sent,isEmpty);
    expect(await publisher.authorize(),isFalse);
    expect(sent,isEmpty);
    gps.permitted=true;gps.accuracy=80;
    expect(await publisher.authorize(),isTrue);
    expect(await publisher.ensureFresh(),isFalse);expect(sent,isEmpty);
    gps.accuracy=5;gps.stale=true;
    expect(await publisher.ensureFresh(),isFalse);expect(sent,isEmpty);
    expect(publisher.measured,isNull,reason:'the own map shows no place the server refused');
    gps.stale=false;
    expect(await publisher.ensureFresh(),isTrue);expect(sent,hasLength(1));
    expect(publisher.measured!.toJson(),sent.single.point.toJson());
    expect(publisher.fresh,isTrue);
    expect(sent.single.sequence,sent.single.recordedAt.millisecondsSinceEpoch);
    await publisher.hold();
    final beforeHold=gps.reads;
    await tester.pump(const Duration(seconds:12));
    expect(gps.reads,beforeHold);
    expect(await publisher.ensureFresh(),isFalse);
    publisher.release();
    expect(await publisher.ensureFresh(),isTrue);expect(sent,hasLength(2));
    expect(sent[1].sequence,greaterThan(sent[0].sequence));
    gps.deferred=Completer<LocationUpdate>();
    final pending=publisher.ensureFresh();
    await tester.pump();
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
    gps.deferred!.complete(gps.observation());
    expect(await pending,isFalse);expect(sent,hasLength(2));expect(publisher.fresh,isFalse);
    final pausedReads=gps.reads;
    await tester.pump(const Duration(seconds:20));
    expect(gps.reads,pausedReads);
    gps.deferred=null;
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    expect(await publisher.ensureFresh(),isTrue);expect(sent,hasLength(3));
    publisher.require(false);
    final beforeOffline=gps.reads;
    await tester.pump(const Duration(seconds:20));
    expect(gps.reads,beforeOffline);
    expect(gps.cancels,greaterThan(0));
    await tester.runAsync(()=>deps.auth.logout());
    expect(publisher.measured,isNull,reason:'the next captain does not see where this one was');
  });

  testWidgets('original C21/C01 permission and heartbeat integration refreshes version before offline',
      (tester) async {
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final gps=FakeGps();
    var state='offline';
    var version=4;
    final writes=<String>[];
    final samples=<LocationUpdate>[];
    final deps=AppDependencies(role:'captain',enableCashCycle:true,
      captainLocationSource:gps,captainLocationPolicy:policy,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r) async {
        expect(r.headers['authorization'],'Bearer access-token-verified');
        Captain projection()=>Captain(id:actor,fullName:'كابتن فعلي',phone:'+967777123456',
          status:'approved',availability:state,version:version);
        if(r.url.path=='/api/v1/captains/me')return jsonResponse(projection().toJson());
        if(r.url.path=='/api/v1/captains/me/availability'){
          expect(r.headers['if-match'],'"$version"');writes.add(r.headers['if-match']!);
          state=(jsonDecode(r.body) as Map<String,dynamic>)['state'] as String;
          version++;return jsonResponse(projection().toJson());
        }
        if(r.url.path=='/api/v1/captains/me/location'){
          expect(state,'online');samples.add(LocationUpdate.fromJson(jsonDecode(r.body) as Map<String,dynamic>));
          version++;return http.Response('',204);
        }
        throw StateError('Unexpected request: ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:deps));
    for(var i=0;i<60 && find.byKey(const ValueKey('screen-53')).evaluate().isEmpty;i++){
      await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
      await tester.pump(const Duration(milliseconds:20));
    }
    await tapKey(tester,'captain-53-fig-32:2676');
    expect(find.byKey(const ValueKey('screen-21')),findsOneWidget);
    await tapKey(tester,'captain-21-fig-19:2120');
    expect(writes,isEmpty);expect(samples,isEmpty);
    expect(find.byKey(const ValueKey('screen-21')),findsOneWidget);
    gps.permitted=true;
    await tapKey(tester,'captain-21-fig-19:2120');
    expect(find.byKey(const ValueKey('screen-1')),findsOneWidget);
    for(var i=0;i<20 && samples.isEmpty;i++){
      await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
      await tester.pump(const Duration(milliseconds:20));
    }
    expect(samples,isNotEmpty);
    expect(writes,['"4"']);
    final latest=version;
    await tapKey(tester,'captain-01-fig-19:2118');
    expect(writes.last,'"$latest"');
    expect(state,'offline');
    expect(find.byKey(const ValueKey('screen-21')),findsOneWidget);
    final count=samples.length;
    await tester.pump(const Duration(seconds:12));expect(samples,hasLength(count));
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('visible native lease continues only the verified in-progress trip in background',
      (tester)async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final deps=AppDependencies(role:'captain',baseUri:Uri.parse('https://api.test'),
        vault:MemoryVault()..value=session(),transport:MockClient((_)async=>http.Response('',204)));
    await tester.runAsync(()=>deps.auth.restore());
    final gps=FakeTripGps()..permitted=true;
    final sent=<LocationUpdate>[];
    var ongoing=true,verified=0;
    const tripId='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';
    final publisher=CaptainLocationPublisher((bound,fix)async{
      expect(bound.actorId,actor);sent.add(fix);
    },deps.auth,gps,CaptainLocationPolicy(interval:const Duration(seconds:5),
        maximumAge:const Duration(seconds:15),maximumAccuracyMeters:10,allowBackgroundTripTracking:true),
        verifyMeteredTrip:(bound,id)async{
          expect(bound.actorId,actor);expect(id,tripId);verified++;return ongoing;
        });
    addTearDown((){publisher.dispose();deps.dispose();});
    publisher.require(true);
    expect(await publisher.authorize(),isTrue);
    expect(await publisher.ensureFresh(),isTrue);
    expect(gps.starts,0,reason:'Idle online must not start a location service');
    publisher.setMeteredTrip(tripId);
    await tester.pump();
    expect(gps.starts,1);expect(publisher.backgroundTracking,isTrue);
    // The service outlives the 15-minute token, which is renewed behind it, but never the longest trip.
    expect(gps.expiry!.isAfter(deps.auth.session!.expiresAt),isTrue);
    expect(gps.expiry!.isAfter(DateTime.now().toUtc().add(CaptainLocationPublisher.trackingLimit)),isFalse);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
    expect(await publisher.ensureFresh(),isTrue);
    expect(verified,greaterThan(0));
    final count=sent.length;
    ongoing=false;
    expect(await publisher.ensureFresh(),isFalse);
    expect(sent,hasLength(count),reason:'A terminal trip must not upload more locations');
    expect(gps.running,isFalse);expect(publisher.backgroundTracking,isFalse);
    final reads=gps.reads;
    await tester.pump(const Duration(seconds:20));expect(gps.reads,reads);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    expect(await publisher.ensureFresh(),isFalse,
      reason:'The stale local in-progress state must not restart location after terminal verification');
    publisher.setMeteredTrip(null);publisher.require(false);
    await tester.pump();
    expect(gps.starts,1,reason:'A stopped lease must not silently restart');
  });

  testWidgets('notification stop and denied service do not authorize background upload',
      (tester)async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final deps=AppDependencies(role:'captain',baseUri:Uri.parse('https://api.test'),
      vault:MemoryVault()..value=session(),transport:MockClient((_)async=>http.Response('',204)));
    await tester.runAsync(()=>deps.auth.restore());
    final gps=FakeTripGps()..permitted=true;
    final sent=<LocationUpdate>[];
    final publisher=CaptainLocationPublisher((_,fix)async{sent.add(fix);},
      deps.auth,gps,CaptainLocationPolicy(interval:const Duration(seconds:5),
        maximumAge:const Duration(seconds:15),maximumAccuracyMeters:10,allowBackgroundTripTracking:true),
        verifyMeteredTrip:(_,_)async=>true);
    addTearDown((){publisher.dispose();deps.dispose();});
    publisher.require(true);expect(await publisher.authorize(),isTrue);
    publisher.setMeteredTrip('bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb');
    await tester.pump();
    expect(gps.starts,1);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
    gps.running=false; // Native notification's stop action.
    final count=sent.length,reads=gps.reads;
    expect(await publisher.ensureFresh(),isFalse);
    expect(sent,hasLength(count));expect(gps.reads,reads);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pump();
    expect(gps.starts,1);
    publisher.setMeteredTrip(null);gps.allowStart=false;
    publisher.setMeteredTrip('cccccccc-cccc-4ccc-8ccc-cccccccccccc');
    await tester.pump();
    expect(gps.starts,2);expect(publisher.backgroundTracking,isFalse);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
    expect(await publisher.ensureFresh(),isFalse);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    publisher.require(false);
  });

  testWidgets('native background channel exposes only lease deadline and stop controls',(tester)async {
    final messenger=TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
    final calls=<String>[];
    messenger.setMockMethodCallHandler(AndroidDeviceLocationSource.channel,(call)async{
      calls.add(call.method);
      if(call.method=='startTripTracking'){
        expect(call.arguments,{'expiresAt':1780000000000});
        return true;
      }
      if(call.method=='tripTrackingActive')return true;
      return null;
    });
    addTearDown(()=>messenger.setMockMethodCallHandler(AndroidDeviceLocationSource.channel,null));
    const source=AndroidDeviceLocationSource();
    expect(await source.startTripTracking(DateTime.fromMillisecondsSinceEpoch(1780000000000,isUtc:true)),isTrue);
    expect(await source.tripTrackingActive(),isTrue);
    await source.stopTripTracking();
    expect(calls,['startTripTracking','tripTrackingActive','stopTripTracking']);
  });
}
