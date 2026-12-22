import 'dart:async';
import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_app/src/device_location/device_location_source.dart' show LocationSettingsSource;
import 'package:nuqla_app/src/device_location/rider_device_pickup.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,session,address,jsonResponse,tapKey;
import 'trip_recovery_original_runtime_test.dart' show MemoryJournal,MemoryCancellationJournal;

base class FakePickup implements DeviceLocationSource {
  bool allowed=false,stale=false;
  double accuracy=5;
  int reads=0,permissions=0,cancels=0;
  @override
  Future<bool> authorize()async{permissions++;return allowed;}
  @override
  Future<LocationUpdate> read()async{
    reads++;
    final time=DateTime.now().toUtc().subtract(Duration(seconds:stale?60:1));
    final stamp=DateTime.fromMillisecondsSinceEpoch(time.millisecondsSinceEpoch,isUtc:true);
    return LocationUpdate(point:const GeoPoint(latitude:15.34,longitude:44.21),
      recordedAt:stamp,accuracyMeters:accuracy,sequence:stamp.millisecondsSinceEpoch);
  }
  @override
  Future<void> cancel()async{cancels++;}
}
/// A phone whose settings page can be opened from the app.
final class FakePhone extends FakePickup implements LocationSettingsSource {
  int opened=0;
  @override
  Future<bool> openSettings()async{opened++;return true;}
}
RiderPickupPolicy get policy=>RiderPickupPolicy(maximumAge:const Duration(seconds:15),
  maximumAccuracyMeters:10,maximumSnapMeters:50,confirmationLifetime:const Duration(minutes:2));

void main(){
  testWidgets('native rider bridge preserves observed coordinates and timestamp', (tester)async{
    final messenger=TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
    final calls=<String>[];
    messenger.setMockMethodCallHandler(AndroidRiderLocationSource.channel,(call)async{
      calls.add(call.method);
      if(call.method=='authorize')return true;
      if(call.method=='read')return {'latitude':15.34,'longitude':44.21,'accuracy':4.0,'timeMillis':1780000000000};
      return null;
    });
    addTearDown(()=>messenger.setMockMethodCallHandler(AndroidRiderLocationSource.channel,null));
    const source=AndroidRiderLocationSource();
    expect(await source.authorize(),isTrue);
    final fix=await source.read();
    expect(fix.point.latitude,15.34);expect(fix.accuracyMeters,4);
    expect(fix.recordedAt.millisecondsSinceEpoch,fix.sequence);
    await source.cancel();expect(calls,['authorize','read','cancel']);
  });
  testWidgets('original destination and R20 use real GPS, reject denied/stale/far fixes and quote only after confirmation',
      (tester)async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    const economy='55555555-5555-4555-8555-555555555555';
    const taxi='66666666-6666-4666-8666-666666666666';
    const family='77777777-7777-4777-8777-777777777777';
    const pickup=Address(id:'88888888-8888-4888-8888-888888888888',
      label:'عنوان انطلاق فعلي',formattedAddress:'عنوان انطلاق فعلي، صنعاء',
      point:GeoPoint(latitude:15.3401,longitude:44.2101));
    const distant=Address(id:'99999999-9999-4999-8999-999999999999',
      label:'عنوان بعيد',formattedAddress:'عنوان بعيد',point:GeoPoint(latitude:15.6,longitude:44.5));
    final now=DateTime.now().toUtc();
    final quote=FareQuote(id:'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',
      categoryId:economy,categoryName:'اقتصادي',seats:4,
      amount:const Money(minorUnits:490,currency:'YER'),
      distanceMeters:1500,durationSeconds:90,pickupEtaMinSeconds:45,
      pickupEtaMaxSeconds:60,available:true,expiresAt:now.add(const Duration(minutes:5)),tariffVersion:1);
    final gps=FakePickup();
    var reverse=0,fares=0,far=true;
    final deps=AppDependencies(role:'rider',enableCashCycle:true,
      riderLocationSource:gps,riderPickupPolicy:policy,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      riderFareQualification:RiderFareQualification(economyCategoryId:economy,
        taxiCategoryId:taxi,familyCategoryId:family,confirmedPickup:(_)async{
          throw StateError('Device capture must not fall back to a supplied pickup');
        }),
      transport:MockClient((r)async{
        expect(r.headers['authorization'],'Bearer access-token-verified');
        switch(r.url.path){
          case '/api/v1/me/places':return jsonResponse({'items':[]});
          case '/api/v1/locations/search':return jsonResponse(AddressPage(items:[address]).toJson());
          case '/api/v1/locations/reverse':
            reverse++;expect(r.method,'POST');
            expect(jsonDecode(r.body),const GeoPoint(latitude:15.34,longitude:44.21).toJson());
            return jsonResponse((far?distant:pickup).toJson());
          case '/api/v1/fare-quotes/options':
            fares++;expect(jsonDecode(r.body),FareRequest(pickup:pickup,destination:address).toJson());
            return jsonResponse(FareOptions(quotes:[quote]).toJson());
          default:throw StateError('Unexpected request ${r.url.path}');
        }
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await tester.pumpAndSettle();
    await tapKey(tester,'rider-02-fig-19:1982');
    await tester.enterText(find.byKey(const ValueKey('design-field-query')),'صنعاء');
    await tapKey(tester,'design-search-submit');
    await tapKey(tester,'rider-29-fig-19:2046');
    expect(find.byKey(const ValueKey('screen-20')),findsOneWidget);
    expect(gps.permissions,1);expect(gps.reads,0);expect(fares,0);
    gps.allowed=true;gps.stale=true;
    await tapKey(tester,'rider-20-fig-19:2038');
    expect(reverse,0);expect(fares,0);
    gps.stale=false;gps.accuracy=80;
    await tapKey(tester,'rider-20-fig-19:2038');
    expect(reverse,0);expect(fares,0);
    gps.accuracy=5;
    await tapKey(tester,'rider-20-fig-19:2038');
    expect(reverse,1);expect(fares,0);
    expect(find.text('عنوان بعيد'),findsNothing);
    far=false;
    await tapKey(tester,'rider-20-fig-19:2038');
    expect(reverse,2);expect(fares,0);
    expect(find.text('عنوان انطلاق فعلي'),findsOneWidget);
    expect(find.text('عنوان انطلاق فعلي، صنعاء'),findsOneWidget);
    expect(find.text('تأكيد الموقع'),findsOneWidget);
    await tapKey(tester,'rider-20-fig-19:2038');
    expect(fares,1);expect(find.byKey(const ValueKey('screen-4')),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('manual R20 pin resolves only deliberate selection and discards late prior address',
      (tester)async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    const economy='55555555-5555-4555-8555-555555555555';
    const taxi='66666666-6666-4666-8666-666666666666';
    const family='77777777-7777-4777-8777-777777777777';
    const previous=Address(id:'99999999-9999-4999-8999-999999999999',
      label:'عنوان سابق',formattedAddress:'عنوان سابق',point:GeoPoint(latitude:15.341,longitude:44.211));
    const pickup=Address(id:'88888888-8888-4888-8888-888888888888',
      label:'نقطة مختارة',formattedAddress:'نقطة مختارة، صنعاء',
      point:GeoPoint(latitude:15.342,longitude:44.212));
    final gps=FakePickup(); // Precise GPS permission denied.
    VoidCallback? move;
    ValueChanged<GeoPoint>? select;
    GeoPoint? displayed;
    final pending=Completer<Address>();
    var reverse=0,fares=0;
    final quote=FareQuote(id:'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',categoryId:economy,
      categoryName:'اقتصادي',seats:4,amount:const Money(minorUnits:490,currency:'YER'),
      distanceMeters:1500,durationSeconds:90,pickupEtaMinSeconds:45,pickupEtaMaxSeconds:60,
      available:true,expiresAt:DateTime.now().toUtc().add(const Duration(minutes:5)),tariffVersion:1);
    final deps=AppDependencies(role:'rider',enableCashCycle:true,enableTripRecovery:true,
      enableTripTracking:true,enableGoogleTripMap:true,enableGooglePickupMap:true,
      tripPollInterval:const Duration(seconds:5),bookingJournal:MemoryJournal(),
      cancellationJournal:MemoryCancellationJournal(),riderLocationSource:gps,riderPickupPolicy:policy,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      riderFareQualification:RiderFareQualification(economyCategoryId:economy,
        taxiCategoryId:taxi,familyCategoryId:family,confirmedPickup:(_)async=>null),
      pickupMapBuilder:(anchor,candidate,moving,selected){
        expect(anchor.toJson(),address.point.toJson());
        displayed=candidate;move=moving;select=selected;
        return const SizedBox.expand(key:ValueKey('pickup-map-slot'));
      },
      transport:MockClient((r)async{
        expect(r.headers['authorization'],'Bearer access-token-verified');
        switch(r.url.path){
          case '/api/v1/me/places':return jsonResponse({'items':[]});
          case '/api/v1/trips':return jsonResponse(TripPage(items:[]).toJson());
          case '/api/v1/locations/search':return jsonResponse(AddressPage(items:[address]).toJson());
          case '/api/v1/locations/reverse':
            reverse++;
            if(jsonDecode(r.body)['latitude']==previous.point.latitude)
              return jsonResponse((await pending.future).toJson());
            expect(jsonDecode(r.body),pickup.point.toJson());
            return jsonResponse(pickup.toJson());
          case '/api/v1/fare-quotes/options':
            fares++;expect(jsonDecode(r.body),FareRequest(pickup:pickup,destination:address).toJson());
            return jsonResponse(FareOptions(quotes:[quote]).toJson());
          default:throw StateError('Unexpected request ${r.url.path}');
        }
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await tester.pumpAndSettle();
    await tapKey(tester,'rider-02-fig-19:1982');
    await tester.enterText(find.byKey(const ValueKey('design-field-query')),'صنعاء');
    await tapKey(tester,'design-search-submit');
    await tapKey(tester,'rider-29-fig-19:2046');
    final slot=find.byKey(const ValueKey('pickup-map-slot'));
    expect(slot,findsOneWidget);expect(tester.getSize(slot),const Size(390,844));
    expect(displayed,isNull);expect(gps.reads,0);expect(reverse,0);expect(fares,0);
    // A camera anchor is not a selection or a confirmed pickup.
    await tester.runAsync(()async {
      select!(pickup.point);
      await Future<void>.delayed(const Duration(milliseconds:30));
    });
    expect(reverse,0);
    await tester.runAsync(()async {
      move!();select!(previous.point);
      await Future<void>.delayed(const Duration(milliseconds:50));
    });
    await tester.pump();
    expect(reverse,1);expect(fares,0);
    expect(find.byKey(const ValueKey('rider-20-fig-19:2038')),findsNothing);
    await tester.runAsync(()async {
      move!();select!(pickup.point);
      await Future<void>.delayed(const Duration(milliseconds:100));
    });
    await tester.pumpAndSettle();
    expect(reverse,2);expect(displayed?.toJson(),pickup.point.toJson());
    expect(find.text('نقطة مختارة'),findsOneWidget);expect(fares,0);
    await tester.runAsync(()async {
      pending.complete(previous);
      await Future<void>.delayed(const Duration(milliseconds:100));
    });
    await tester.pumpAndSettle();
    expect(find.text('عنوان سابق'),findsNothing);
    expect(displayed?.toJson(),pickup.point.toJson());
    final staleMove=move!,staleSelect=select!;
    await tapKey(tester,'rider-20-fig-19:2038');
    expect(fares,1);expect(find.byKey(const ValueKey('screen-4')),findsOneWidget);
    staleMove();staleSelect(previous.point);
    await tester.pumpAndSettle();
    expect(reverse,2);expect(fares,1);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  const place=Address(id:'88888888-8888-4888-8888-888888888888',label:'نقطة مختارة',
    formattedAddress:'نقطة مختارة، صنعاء',point:GeoPoint(latitude:15.34,longitude:44.21));
  Future<AppDependencies> open(WidgetTester tester,FakePickup gps,{List<Map<String,dynamic>>? saved,List<Map<String,dynamic>>? priced})async{
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'rider',enableCashCycle:true,riderLocationSource:gps,riderPickupPolicy:policy,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      riderFareQualification:RiderFareQualification(economyCategoryId:'55555555-5555-4555-8555-555555555555',
        taxiCategoryId:'66666666-6666-4666-8666-666666666666',familyCategoryId:'77777777-7777-4777-8777-777777777777',
        confirmedPickup:(_)async=>null),
      transport:MockClient((r)async{
        switch(r.url.path){
          case '/api/v1/me/places':
            if(r.method=='GET')return jsonResponse({'items':[]});
            final body=jsonDecode(r.body) as Map<String,dynamic>;saved!.add(body);
            return jsonResponse({...body,'id':'99999999-9999-4999-8999-999999999999','version':1});
          case '/api/v1/locations/search':return jsonResponse(const AddressPage(items:[]).toJson());
          case '/api/v1/locations/reverse':return jsonResponse(place.toJson());
          case '/api/v1/fare-quotes/options':
            priced!.add(jsonDecode(r.body) as Map<String,dynamic>);
            return jsonResponse(const FareOptions(quotes:[]).toJson());
          default:throw StateError('Unexpected request ${r.url.path}');
        }
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await tester.pumpAndSettle();
    return deps;
  }
  Finder shown(int screen)=>find.byKey(ValueKey('screen-$screen'));

  testWidgets('a refused location opens original 30, and returning from the settings tries again',(tester)async{
    final gps=FakePhone();
    await open(tester,gps);
    await tapKey(tester,'rider-02-fig-19:1982');
    await tapKey(tester,'rider-03-local-2-20-20-185');
    expect(shown(30),findsOneWidget);expect(shown(20),findsNothing);
    expect(find.text('خدمات الموقع متوقفة'),findsOneWidget);expect(find.text('فتح الإعدادات'),findsOneWidget);
    expect(gps.permissions,1);
    // Coming back to the app without having gone to the settings asks nothing.
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pumpAndSettle();expect(gps.permissions,1);
    await tapKey(tester,'rider-30-local-0-2-20-739');expect(gps.opened,1);
    gps.allowed=true;
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pumpAndSettle();
    expect(shown(20),findsOneWidget);expect(shown(30),findsNothing);
    await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:100)));await tester.pumpAndSettle();
    expect(find.text('نقطة مختارة'),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a search without results offers the map for a destination and for a saved place',(tester)async{
    final gps=FakePickup()..allowed=true;
    final saved=<Map<String,dynamic>>[],priced=<Map<String,dynamic>>[];
    await open(tester,gps,saved:saved,priced:priced);
    Future<void> search()async{
      await tester.enterText(find.byKey(const ValueKey('design-field-query')),'لا شيء');
      await tapKey(tester,'design-search-submit');expect(shown(51),findsOneWidget);
      await tapKey(tester,'rider-51-fig-32:2596');expect(shown(20),findsOneWidget);
    }
    await tapKey(tester,'rider-02-fig-19:1982');
    await search();
    // The chosen point is where the rider goes, so the pickup is still asked for and nothing is priced.
    await tapKey(tester,'rider-20-fig-19:2038');
    expect(shown(20),findsOneWidget);expect(priced,isEmpty);
    await tester.pumpWidget(const SizedBox());
    await open(tester,gps,saved:saved,priced:priced);
    await tapKey(tester,'rider-02-fig-19:1982');
    await tapKey(tester,'rider-03-local-4-15-20-337');expect(shown(15),findsOneWidget);
    await tapKey(tester,'design-select-address');
    await search();
    await tapKey(tester,'rider-20-fig-19:2038');
    expect(shown(15),findsOneWidget);expect(find.text('نقطة مختارة، صنعاء'),findsOneWidget);
    await tapKey(tester,'rider-15-fig-19:2040');
    expect(saved.single['address'],place.toJson());expect(saved.single['kind'],'work');
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
