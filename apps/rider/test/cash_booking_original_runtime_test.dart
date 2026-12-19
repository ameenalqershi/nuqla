import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault, actor, address, session, jsonResponse, tapKey;

void main() {
  testWidgets('original cash selection and booking retry use one frozen request; trip screens follow server state',
      (tester) => _book(tester));
  testWidgets('a new rider is asked for a name once, and it is saved before the booking',
      (tester) => _book(tester,named:false));
}

/// Books in cash through the original screens. A rider who is not [named] has just signed up.
Future<void> _book(WidgetTester tester,{bool named=true}) async {
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    const economy='55555555-5555-4555-8555-555555555555';
    const taxi='66666666-6666-4666-8666-666666666666';
    const family='77777777-7777-4777-8777-777777777777';
    const tripId='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';
    const captainId='cccccccc-cccc-4ccc-8ccc-cccccccccccc';
    const pickup=Address(id:'88888888-8888-4888-8888-888888888888',
      label:'انطلاق مؤكد',formattedAddress:'عنوان الانطلاق',point:GeoPoint(latitude:15.34,longitude:44.21));
    const method=PaymentMethod(id:'8434293b-ae71-4edc-b9fa-1b9348ae078e',
      kind:'cash',label:'نقداً',enabled:true);
    final now=DateTime.now().toUtc();
    final quote=FareQuote(id:'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',
      categoryId:economy,categoryName:'اقتصادي',seats:4,
      amount:const Money(minorUnits:490,currency:'YER'),
      distanceMeters:1500,durationSeconds:90,pickupEtaMinSeconds:45,
      pickupEtaMaxSeconds:60,available:true,expiresAt:now.add(const Duration(minutes:5)),tariffVersion:1);
    Trip trip(String status,int version) => Trip(
      id:tripId,referenceNumber:'NU-BOOKING',riderId:actor,
      rider:const TripParty(id:actor,displayName:'راكب فعلي'),
      captainId:status=='searching'?null:captainId,
      captain:status=='searching'?null:const TripParty(id:captainId,displayName:'كابتن فعلي'),
      vehicle:status=='searching'?null:const TripVehicle(make:'Nissan',model:'Sunny',
        color:'White',plate:'REAL-23',categoryName:'اقتصادي',seats:4),
      pickupEtaSeconds:status=='assigned'?75:null,
      paymentMethod:method,timeline:[TripStatusEvent(status:'searching',occurredAt:now)],
      bookedAt:now,status:status,pickup:pickup,destination:address,quote:quote,
      paymentStatus:'pending',version:version,updatedAt:now);
    final keys=<String>[];
    final bodies=<String>[];
    var reads=0;
    var name=named?'راكب فعلي':'';
    final names=<String>[];
    Profile profile()=>Profile(id:actor,fullName:name,phone:'+967777123456',status:'active',version:1+names.length);
    final deps=AppDependencies(role:'rider',enableCashCycle:true,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      riderFareQualification:RiderFareQualification(economyCategoryId:economy,
        taxiCategoryId:taxi,familyCategoryId:family,confirmedPickup:(_) async=>pickup),
      transport:MockClient((r) async {
        expect(r.headers['authorization'],'Bearer access-token-verified');
        switch(r.url.path) {
          case '/api/v1/me':
            if(r.method=='PUT') {
              expect(keys,isEmpty);
              name=(jsonDecode(r.body) as Map<String,dynamic>)['fullName'] as String;
              names.add(name);
            }
            return jsonResponse(profile().toJson());
          case '/api/v1/me/places': return jsonResponse({'items':[]});
          case '/api/v1/locations/search': return jsonResponse(AddressPage(items:[address]).toJson());
          case '/api/v1/fare-quotes/options': return jsonResponse(FareOptions(quotes:[quote]).toJson());
          case '/api/v1/payment-methods':
            return jsonResponse(PaymentMethodPage(items:[method]).toJson());
          case '/api/v1/trips':
            expect(r.method,'POST');
            expect(jsonDecode(r.body),BookingRequest(quoteId:quote.id,paymentMethodId:method.id,
              pickup:pickup,destination:address).toJson());
            keys.add(r.headers['idempotency-key']!);bodies.add(r.body);
            if(keys.length==1)return http.Response('temporary',503);
            return jsonResponse(trip('searching',1).toJson());
          case '/api/v1/trips/$tripId':
            expect(r.method,'GET');
            reads++;
            return jsonResponse(trip(reads==1?'assigned':'arrived',reads+1).toJson());
          case '/api/v1/trips/$tripId/start-code':
            return jsonResponse(TripStartCode(code:'628194',expiresAt:now.add(const Duration(minutes:2))).toJson());
          default: throw StateError('Unexpected request: ${r.method} ${r.url.path}');
        }
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,
      start:1,home:2,dependencies:deps));
    await tester.pumpAndSettle();
    await tapKey(tester,'rider-02-fig-19:1982');
    await tester.enterText(find.byKey(const ValueKey('design-field-query')),'صنعاء');
    await tapKey(tester,'design-search-submit');
    await tapKey(tester,'rider-29-fig-19:2046');
    expect(find.byKey(const ValueKey('screen-4')),findsOneWidget);
    // Confirming a fare cannot issue a booking until cash is confirmed.
    await tapKey(tester,'rider-04-fig-19:2058');
    expect(find.byKey(const ValueKey('screen-22')),findsOneWidget);
    expect(keys,isEmpty);
    expect(find.text('YER 25,000'),findsNothing);
    await tapKey(tester,'rider-22-local-4-None-20-754');
    expect(find.byKey(const ValueKey('screen-4')),findsOneWidget);
    expect(keys,isEmpty);
    await tapKey(tester,'rider-04-fig-19:2058');
    if(!named) {
      // Backing out books nothing; a name that is too short is refused.
      expect(find.text('ما اسمك؟'),findsOneWidget);
      expect(keys,isEmpty);
      await tester.enterText(find.byKey(const ValueKey('change-value')),'م');
      await tapKey(tester,'change-next');
      expect(names,isEmpty);expect(keys,isEmpty);
      ScaffoldMessenger.of(tester.element(find.byKey(const ValueKey('screen-4')))).clearSnackBars();
      await tester.pumpAndSettle();
      await tapKey(tester,'rider-04-fig-19:2058');
      await tester.enterText(find.byKey(const ValueKey('change-value')),'  منى صالح ');
      await tapKey(tester,'change-next');
      expect(names,['منى صالح']);
    }
    expect(find.text('ما اسمك؟'),findsNothing);
    expect(find.byKey(const ValueKey('screen-4')),findsOneWidget);
    expect(keys,hasLength(1));
    await tapKey(tester,'rider-04-fig-19:2058');
    expect(keys,hasLength(2));expect(keys[0],keys[1]);expect(bodies[0],bodies[1]);
    expect(find.byKey(const ValueKey('screen-32')),findsOneWidget);
    expect(find.text('اقتصادي • YER 800'),findsNothing);
    await tapKey(tester,'rider-32-fig-19:2080');
    expect(find.byKey(const ValueKey('screen-33')),findsOneWidget);
    expect(find.text('كابتن فعلي'),findsOneWidget);
    expect(find.text('سامي علي • ★ 4.9'),findsNothing);
    await tapKey(tester,'rider-33-fig-19:2082');
    expect(find.byKey(const ValueKey('screen-34')),findsOneWidget);
    await tapKey(tester,'rider-34-fig-19:2084');
    expect(find.byKey(const ValueKey('screen-35')),findsOneWidget);
    expect(find.text('628194'),findsOneWidget);
    expect(find.text('7  4  8  2'),findsNothing);
    // Still arrived on the server, not a simulated in-progress state.
    await tapKey(tester,'rider-35-fig-19:2086');
    expect(find.byKey(const ValueKey('screen-36')),findsNothing);
    expect(reads,3);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
}
