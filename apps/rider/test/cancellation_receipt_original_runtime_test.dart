import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,actor,address,session,jsonResponse,tapKey;

const tripId='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';
const captainId='cccccccc-cccc-4ccc-8ccc-cccccccccccc';
const cancelId='dddddddd-dddd-4ddd-8ddd-dddddddddddd';
const economy='55555555-5555-4555-8555-555555555555';
const taxi='66666666-6666-4666-8666-666666666666';
const family='77777777-7777-4777-8777-777777777777';
const pickup=Address(id:'88888888-8888-4888-8888-888888888888',
  label:'انطلاق مؤكد',formattedAddress:'عنوان الانطلاق',
  point:GeoPoint(latitude:15.34,longitude:44.21));
const method=PaymentMethod(id:'8434293b-ae71-4edc-b9fa-1b9348ae078e',kind:'cash',label:'نقداً',enabled:true);

class CashFixture {
  final now=DateTime.now().toUtc();
  final cancelKeys=<String>[];
  final cancelBodies=<String>[];
  int quoteCalls=0;
  int receipts=0;
  bool receiptAvailable=false;
  bool completion=false,ratingsEnabled=false;
  final ratingKeys=<String>[],ratingBodies=<String>[];
  late final quote=FareQuote(id:'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',
    categoryId:economy,categoryName:'اقتصادي',seats:4,
    amount:const Money(minorUnits:490,currency:'YER'),
    distanceMeters:1500,durationSeconds:90,pickupEtaMinSeconds:45,pickupEtaMaxSeconds:60,
    available:true,expiresAt:now.add(const Duration(minutes:5)),tariffVersion:1);
  Trip trip(String status,int version)=>Trip(
    id:tripId,referenceNumber:'NU-REAL',riderId:actor,
    rider:const TripParty(id:actor,displayName:'راكب فعلي'),
    captainId:status=='completed'?captainId:null,
    captain:status=='completed'?const TripParty(id:captainId,displayName:'كابتن فعلي'):null,
    vehicle:status=='completed'?const TripVehicle(make:'Nissan',model:'Sunny',color:'White',
      plate:'REAL-23',categoryName:'اقتصادي',seats:4):null,
    paymentMethod:method,timeline:[TripStatusEvent(status:'searching',occurredAt:now)],
    bookedAt:now,status:status,pickup:pickup,destination:address,quote:quote,
    paymentStatus:'pending',version:version,updatedAt:now,
    finalFare:status=='completed'?const Money(minorUnits:133750,currency:'YER'):null,
    completedAt:status=='completed'?now:null,
    cancellationReasonCode:status=='cancelled'?'changed':null);
  late final deps=AppDependencies(role:'rider',enableCashCycle:true,enableTripRatings:ratingsEnabled,
    baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
    riderFareQualification:RiderFareQualification(economyCategoryId:economy,taxiCategoryId:taxi,
      familyCategoryId:family,confirmedPickup:(_) async=>pickup,
      cancellationReasons:const {'changed':'تغيرت خطتي'}),
    transport:MockClient((r) async {
      expect(r.headers['authorization'],'Bearer access-token-verified');
      switch(r.url.path) {
        case '/api/v1/me/places': return jsonResponse({'items':[]});
        case '/api/v1/locations/search': return jsonResponse(AddressPage(items:[address]).toJson());
        case '/api/v1/fare-quotes/options': return jsonResponse(FareOptions(quotes:[quote]).toJson());
        case '/api/v1/payment-methods': return jsonResponse(PaymentMethodPage(items:[method]).toJson());
        case '/api/v1/trips':
          expect(r.method,'POST');return jsonResponse(trip('searching',1).toJson());
        case '/api/v1/trips/$tripId':
          expect(r.method,'GET');return jsonResponse(trip(completion?'completed':'searching',completion?5:1).toJson());
        case '/api/v1/trips/$tripId/cancellation-quote':
          expect(r.method,'POST');
          expect(jsonDecode(r.body),{'reasonCode':'changed'});quoteCalls++;
          return jsonResponse(CancellationQuote(tripId:tripId,reasonCode:'changed',
            fee:const Money(minorUnits:0,currency:'YER'),currency:'YER',canCancel:true,
            expiresAt:now.add(const Duration(minutes:2)),tripVersion:1,id:cancelId).toJson());
        case '/api/v1/trips/$tripId/actions':
          expect(r.method,'POST');expect(r.headers['if-match'],'"1"');
          expect(jsonDecode(r.body),TripAction(action:'cancel',reasonCode:'changed',
            cancellationQuoteId:cancelId).toJson());
          cancelKeys.add(r.headers['idempotency-key']!);cancelBodies.add(r.body);
          if(cancelKeys.length==1)return http.Response('temporary',503);
          return jsonResponse(trip('cancelled',2).toJson());
        case '/api/v1/trips/$tripId/rating':
          expect(r.method,'POST');
          ratingKeys.add(r.headers['idempotency-key']!);ratingBodies.add(r.body);
          expect(jsonDecode(r.body),{'score':4,'comment':'رحلة جيدة'});
          if(ratingKeys.length==1)return http.Response('lost reply',503);
          return jsonResponse(RatingReceipt(tripId:tripId,score:4).toJson());
        case '/api/v1/trips/$tripId/receipt':
          expect(r.method,'GET');receipts++;
          if(!receiptAvailable)return http.Response('unavailable',409);
          return jsonResponse(TripReceipt(tripId:tripId,receiptNumber:'NU-R-REAL',
            fare:const Money(minorUnits:133750,currency:'YER'),
            waitingFee:const Money(minorUnits:0,currency:'YER'),
            tip:const Money(minorUnits:0,currency:'YER'),
            discount:const Money(minorUnits:0,currency:'YER'),
            paid:const Money(minorUnits:133750,currency:'YER'),
            paymentMethod:method,issuedAt:now).toJson());
        default: throw StateError('Unexpected request: ${r.method} ${r.url.path}');
      }
    }));
  Future<void> book(WidgetTester tester) async {
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await tester.pumpAndSettle();
    await tapKey(tester,'rider-02-fig-19:1982');
    await tester.enterText(find.byKey(const ValueKey('design-field-query')),'صنعاء');
    await tapKey(tester,'design-search-submit');
    await tapKey(tester,'rider-29-fig-19:2046');
    await tapKey(tester,'rider-04-fig-19:2058');
    await tapKey(tester,'rider-22-local-4-None-20-754');
    await tapKey(tester,'rider-04-fig-19:2058');
    expect(find.byKey(const ValueKey('screen-32')),findsOneWidget);
  }
}

void main() {
  testWidgets('original R38 confirms only a valid quoted fee and retries exact cancellation',
      (tester) async {
    final f=CashFixture();await f.book(tester);
    await tapKey(tester,'rider-32-fig-19:2078');
    expect(find.byKey(const ValueKey('screen-38')),findsOneWidget);
    await tapKey(tester,'rider-38-fig-32:2562');
    expect(f.cancelKeys,isEmpty);
    await tapKey(tester,'design-field-cancellation-reason');
    await tester.runAsync(() async {
      await tester.tap(find.text('تغيرت خطتي'));await tester.pump();
      await tester.pump(const Duration(milliseconds:350));
      await Future<void>.delayed(const Duration(milliseconds:100));
    });
    await tester.pumpAndSettle();
    expect(f.quoteCalls,1);
    expect(find.text('0 ر.ي'),findsOneWidget);
    await tapKey(tester,'rider-38-fig-32:2562');
    expect(find.byKey(const ValueKey('screen-38')),findsOneWidget);
    expect(f.cancelKeys,hasLength(1));
    await tapKey(tester,'rider-38-fig-32:2562');
    expect(find.byKey(const ValueKey('screen-50')),findsOneWidget);
    expect(f.cancelKeys,hasLength(2));expect(f.cancelKeys[0],f.cancelKeys[1]);
    expect(f.cancelBodies[0],f.cancelBodies[1]);
    await tapKey(tester,'rider-50-fig-32:2564');
    expect(find.byKey(const ValueKey('screen-2')),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original R09/R56 shows actual paid receipt only after server confirmation',
      (tester) async {
    final f=CashFixture()..completion=true;await f.book(tester);
    await tapKey(tester,'rider-32-fig-19:2080');
    expect(find.byKey(const ValueKey('screen-9')),findsOneWidget);
    await tapKey(tester,'rider-09-fig-32:2558');
    expect(find.byKey(const ValueKey('screen-56')),findsNothing);
    f.receiptAvailable=true;
    await tapKey(tester,'rider-09-fig-32:2558');
    expect(find.byKey(const ValueKey('screen-56')),findsOneWidget);
    expect(find.text('فاتورة الرحلة NU-R-REAL'),findsOneWidget);
    expect(find.text('1,337.50 ر.ي'),findsNWidgets(2));
    expect(find.text('YER 1,250'),findsNothing);
    expect(f.receipts,2);
    String? copied;
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform,(call)async{
      if(call.method=='Clipboard.setData')copied=(call.arguments as Map)['text'] as String;
      return null;
    });
    addTearDown(()=>tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform,null));
    await tapKey(tester,'rider-56-local-1-None-20-754');
    await tester.tap(find.text('نسخ الفاتورة'));await tester.pumpAndSettle();
    await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));await tester.pumpAndSettle();
    expect(find.text('نُسخت الفاتورة. الصقها حيث تريد'),findsOneWidget);
    expect(copied,allOf(contains('NU-R-REAL'),contains('من انطلاق مؤكد إلى ${address.label}'),contains('الإجمالي المدفوع: 1,337.50 ر.ي')));
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original R37 explicit stars and comment retry exactly once after ambiguous reply',
      (tester)async{
    final f=CashFixture()..completion=true..ratingsEnabled=true;
    await f.book(tester);
    await tapKey(tester,'rider-32-fig-19:2080');
    await tapKey(tester,'rider-09-local-3-37-195-675');
    expect(find.byKey(const ValueKey('screen-37')),findsOneWidget);
    await tapKey(tester,'rider-37-fig-19:2090');
    expect(find.text('اختر عدد النجوم أولًا'),findsOneWidget);
    expect(f.ratingKeys,isEmpty);
    await tapKey(tester,'rating-star-4');
    final input=find.byKey(const ValueKey('design-field-rating-comment'));
    await tester.enterText(input,'رحلة جيدة');
    await tapKey(tester,'rider-37-fig-19:2090');
    expect(find.byKey(const ValueKey('screen-37')),findsOneWidget);
    expect(tester.widget<TextField>(input).enabled,isFalse);
    expect(f.ratingKeys,hasLength(1));
    await tapKey(tester,'rating-star-5');
    await tapKey(tester,'rider-37-fig-19:2090');
    expect(f.ratingKeys,hasLength(2));expect(f.ratingKeys[0],f.ratingKeys[1]);
    expect(f.ratingBodies[0],f.ratingBodies[1]);
    expect(find.byKey(const ValueKey('screen-9')),findsOneWidget);
    expect(find.byKey(const ValueKey('rider-09-local-3-37-195-675')),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
