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
  Completer<LocationUpdate>? deferred;
  @override
  Future<bool> authorize() async {permissionCalls++;return permitted;}
  LocationUpdate observation() {
    final time=stale?origin.subtract(const Duration(minutes:2)):origin.add(Duration(milliseconds:reads));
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
    gps.stale=false;
    expect(await publisher.ensureFresh(),isTrue);expect(sent,hasLength(1));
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
}
