import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,actor,address,jsonResponse,tapKey;

const tripId='55555555-5555-4555-8555-555555555555';
const riderId='66666666-6666-4666-8666-666666666666';
const captainId='77777777-7777-4777-8777-777777777777';
const permissions=['trp-01.listTrips','trp-01.getTrip'];
Session controlSession(List<String> grants)=>Session(accessToken:'access-token-verified',
  refreshToken:'refresh-token-verified',expiresAt:DateTime.now().toUtc().add(const Duration(minutes:15)),
  actorId:actor,role:'control',permissions:grants);
Trip actualTrip(){
  final now=DateTime.now().toUtc().subtract(const Duration(minutes:10));
  return Trip(id:tripId,referenceNumber:'NU-ACTUAL',riderId:riderId,
    rider:const TripParty(id:riderId,displayName:'راكب حقيقي'),
    captainId:captainId,captain:const TripParty(id:captainId,displayName:'كابتن حقيقي'),
    vehicle:const TripVehicle(make:'Toyota',model:'Yaris',color:'White',plate:'ABC-1',categoryName:'اقتصادي',seats:4),
    paymentMethod:const PaymentMethod(id:'8434293b-ae71-4edc-b9fa-1b9348ae078e',kind:'cash',label:'نقداً',enabled:true),
    timeline:[TripStatusEvent(status:'searching',occurredAt:now),
      TripStatusEvent(status:'assigned',occurredAt:now.add(const Duration(seconds:5)))],
    bookedAt:now,updatedAt:now.add(const Duration(seconds:5)),status:'assigned',version:2,
    pickup:address,destination:const Address(id:'88888888-8888-4888-8888-888888888888',
      label:'الوجهة الفعلية',formattedAddress:'الوجهة الفعلية، صنعاء',point:GeoPoint(latitude:15.35,longitude:44.21)),
    quote:FareQuote(id:'99999999-9999-4999-8999-999999999999',
      categoryId:'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',categoryName:'اقتصادي',seats:4,
      amount:const Money(minorUnits:125000,currency:'YER'),distanceMeters:2500,durationSeconds:180,
      pickupEtaMinSeconds:60,pickupEtaMaxSeconds:120,available:true,
      expiresAt:now.add(const Duration(minutes:5)),tariffVersion:1),paymentStatus:'pending');
}
Future<void> ready(WidgetTester tester,Finder finder)async{
  for(var i=0;i<100&&finder.evaluate().isEmpty;i++){
    await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
    await tester.pump(const Duration(milliseconds:20));
  }
  await tester.pumpAndSettle();expect(finder,findsOneWidget);
}
void main(){
  testWidgets('control original list/detail/events use scoped reads; revoked detail clears selection',
      (tester)async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final trip=actualTrip();
    var lists=0,details=0,deny=false;
    final deps=AppDependencies(role:'control',enableControlTripRead:true,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=controlSession(permissions),
      transport:MockClient((r)async{
        expect(r.method,'GET');expect(r.headers['authorization'],'Bearer access-token-verified');
        if(r.url.path=='/api/v1/trips'){
          lists++;expect(r.url.queryParameters['limit'],'5');
          return jsonResponse(TripPage(items:[trip]).toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId'){
          details++;
          if(deny)return http.Response(jsonEncode({'type':'https://api.test/errors/resource_scope_denied',
            'title':'غير مخول','status':403,'code':'resource_scope_denied','traceId':'test'}),
            403,headers:{'content-type':'application/problem+json'});
          return jsonResponse(trip.toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,
      start:38,home:1,dependencies:deps));
    await ready(tester,find.byKey(const ValueKey('screen-1')));
    await tapKey(tester,'control-01-fig-19:2427');
    await ready(tester,find.text('NU-ACTUAL • الكابتن في الطريق'));
    expect(lists,1);expect(find.text('#NU-1048 • جارية'),findsNothing);
    // The design drew another icon beside each sample row; a live row has the one of its status.
    expect(tester.widget<Icon>(find.descendant(of:find.byWidgetPredicate((w)=>w is DesignIconSlot&&w.binding=='control-trip-icon-0'),matching:find.byType(Icon))).icon,Icons.directions_car_outlined);
    expect(find.byKey(const ValueKey('control-03-fig-19:2210')),findsNothing);
    await tapKey(tester,'control-03-fig-19:2208');
    await ready(tester,find.byKey(const ValueKey('screen-4')));
    expect(details,1);expect(find.text('راكب حقيقي'),findsOneWidget);
    expect(find.text('كابتن حقيقي'),findsOneWidget);
    expect(find.text('الخريطة الحية غير متاحة'),findsOneWidget);
    expect(find.text('شارع الأربعين'),findsNothing);
    await tapKey(tester,'control-04-fig-19:2218');
    await ready(tester,find.byKey(const ValueKey('screen-40')));
    expect(details,2);
    expect(find.byKey(const ValueKey('control-40-fig-19:2220')),findsNothing);
    // What this trip or this role does not allow is no button, and a press on it says why.
    for(final (y,why) in [(152.0,'إعادة التعيين خارج صلاحياتك أو لا تناسب طريقة الدفع'),(228.0,'الاتصال بالطرفين: الإجراء غير متاح'),(304.0,'إلغاء الرحلات خارج صلاحياتك')]){
      await tester.tapAt(Offset(195,y));await tester.pumpAndSettle();
      expect(find.text(why),findsOneWidget);
    }
    await tapKey(tester,'control-40-fig-32:2848');
    await ready(tester,find.byKey(const ValueKey('screen-69')));
    expect(details,3);expect(find.text('تم الحجز'),findsOneWidget);
    expect(find.text('قبول الكابتن'),findsOneWidget);
    expect(find.text('تأكيد الدفع'),findsNothing);
    await tapKey(tester,'control-69-fig-32:3014');
    await ready(tester,find.byKey(const ValueKey('screen-40')));
    deny=true;
    await tapKey(tester,'control-40-fig-19:2625');
    await ready(tester,find.byKey(const ValueKey('screen-4')));
    expect(find.text('راكب حقيقي'),findsNothing);
    expect(find.text('كابتن حقيقي'),findsNothing);
    expect(find.byKey(const ValueKey('control-04-fig-32:2846')),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
  testWidgets('the three choices drawn above the trips ask for all, running and waiting ones',(tester)async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final asked=<String?>[];
    final deps=AppDependencies(role:'control',enableControlTripRead:true,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=controlSession(permissions),
      transport:MockClient((r)async{asked.add(r.url.queryParameters['status']);return jsonResponse(TripPage(items:[actualTrip()]).toJson());}));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:3,dependencies:deps));
    await ready(tester,find.text('NU-ACTUAL • الكابتن في الطريق'));
    for(final chip in ['running','waiting','all']){
      await tapKey(tester,'control-03-$chip');
      await ready(tester,find.text('NU-ACTUAL • الكابتن في الطريق'));
    }
    expect(asked,[null,'inProgress','searching',null]);
    // The choice already shown reads the list again and says so.
    await tapKey(tester,'control-03-all');
    await ready(tester,find.text('حُدّثت قائمة الرحلات'));
    expect(asked,[null,'inProgress','searching',null,null]);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a list that did not load says why, and its row asks again',(tester)async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    var offline=true,asked=0;
    final deps=AppDependencies(role:'control',enableControlTripRead:true,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=controlSession(permissions),
      transport:MockClient((r)async{asked++;if(offline)throw http.ClientException('offline');return jsonResponse(TripPage(items:[actualTrip()]).toJson());}));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:3,dependencies:deps));
    await ready(tester,find.text('تعذر تحميل الرحلات'));
    expect(find.text('تعذّر الاتصال. تحقق من الإنترنت وأعد المحاولة. اضغط هنا للمحاولة.'),findsOneWidget);
    offline=false;
    await tapKey(tester,'control-03-fig-19:2208');
    await ready(tester,find.text('NU-ACTUAL • الكابتن في الطريق'));
    expect(asked,2);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('control without list permission makes no trip request or sample rows',
      (tester)async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'control',enableControlTripRead:true,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=controlSession([]),
      transport:MockClient((r)async=>throw StateError('Unexpected request ${r.url.path}')));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,
      start:38,home:1,dependencies:deps));
    await ready(tester,find.byKey(const ValueKey('screen-1')));
    await tapKey(tester,'control-01-fig-19:2427');
    expect(find.byKey(const ValueKey('screen-3')),findsOneWidget);
    expect(find.text('#NU-1048 • جارية'),findsNothing);
    expect(find.byKey(const ValueKey('control-03-fig-19:2208')),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
  testWidgets('original 40 calls one of the two people of a running trip',(tester)async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final asked=<String>[],dialled=<String>[];
    final deps=AppDependencies(role:'control',enableControlTripRead:true,enableSafety:true,safetyAlertInterval:const Duration(hours:1),
      dial:(phone)async{dialled.add(phone);return true;},
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=controlSession([...permissions,'saf-01.createTripContact']),
      transport:MockClient((r)async{
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(items:[actualTrip()]).toJson());
        if(r.url.path=='/api/v1/trips/$tripId/contact'){
          asked.add((jsonDecode(r.body) as Map)['party'] as String);
          return jsonResponse(ContactSession(contactUri:'tel:+967770000002',expiresAt:DateTime.now().toUtc()).toJson());
        }
        return jsonResponse(actualTrip().toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:1,dependencies:deps));
    await ready(tester,find.byKey(const ValueKey('screen-1')));
    await tapKey(tester,'control-01-fig-19:2427');
    await ready(tester,find.text('NU-ACTUAL • الكابتن في الطريق'));
    await tapKey(tester,'control-03-fig-19:2208');
    await ready(tester,find.byKey(const ValueKey('screen-4')));
    await tapKey(tester,'control-04-fig-19:2218');
    await ready(tester,find.byKey(const ValueKey('screen-40')));
    expect(find.text('رقم الراكب أو الكابتن'),findsOneWidget);
    await tapKey(tester,'control-40-fig-19:2222');
    await ready(tester,find.text('الكابتن كابتن حقيقي'));
    expect(asked,isEmpty);
    await tester.tap(find.text('الكابتن كابتن حقيقي'));await tester.pumpAndSettle();
    for(var i=0;i<40&&dialled.isEmpty;i++){
      await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:10)));await tester.pump();
    }
    expect((asked.single,dialled.single),('captain','+967770000002'));
    expect(find.byKey(const ValueKey('screen-40')),findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });
}
