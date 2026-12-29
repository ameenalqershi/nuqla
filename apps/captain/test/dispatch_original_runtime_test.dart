import 'dart:async';
import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'device_location_original_runtime_test.dart' show FakeGps,policy;
import 'trip_recovery_original_runtime_test.dart' show MemoryCashJournal,MemoryCommandJournal;
import 'original_runtime_test.dart' show MemoryVault,actor,address,session,jsonResponse,tapKey;

const tripId='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';
const offerId='cccccccc-cccc-4ccc-8ccc-cccccccccccc';
const riderId='dddddddd-dddd-4ddd-8ddd-dddddddddddd';
const categoryId='eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee';
const pickup=Address(id:'88888888-8888-4888-8888-888888888888',
    label:'نقطة التقاء فعلية',formattedAddress:'عنوان الانطلاق',
    point:GeoPoint(latitude:15.34,longitude:44.21));
const cashMethod=PaymentMethod(id:'8434293b-ae71-4edc-b9fa-1b9348ae078e',
  kind:'cash',label:'نقداً',enabled:true);

class DispatchFixture {
  final now=DateTime.now().toUtc();
  final requests=<http.Request>[];
  final acceptKeys=<String>[];
  final rejectKeys=<String>[];
  final transitionKeys=<String>[];
  final actions=<String>[];
  int listCalls=0;
  int cashCalls=0;
  bool empty=false;
  bool expiry=false;
  bool rejectMode=false;
  bool loseAccept=true;
  bool wrongCode=false;
  bool rejected=false;
  bool assigned=false;
  bool collected=false,ratingsEnabled=false,callsEnabled=false;
  final ratingKeys=<String>[];
  /// The rider pays electronically: cash is refused until that is decided.
  bool electronic=false;
  /// The phone has no network.
  bool offline=false;
  /// The rider gives up just before the captain accepts.
  bool withdrawn=false;
  int lost=0;
  late final quote=FareQuote(id:'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',
      categoryId:categoryId,categoryName:'فئة فعلية',seats:4,
      amount:const Money(minorUnits:167500,currency:'YER'),
      distanceMeters:1500,durationSeconds:90,pickupEtaMinSeconds:45,
      pickupEtaMaxSeconds:60,available:true,expiresAt:now.add(const Duration(minutes:5)),tariffVersion:1);
  TripOffer get offered=>TripOffer(id:offerId,tripId:tripId,pickup:pickup,destination:address,
    categoryName:'فئة فعلية',pickupDistanceMeters:1700,pickupEtaSeconds:75,
    estimatedEarnings:const Money(minorUnits:134050,currency:'YER'),
    expiresAt:now.add(Duration(seconds:expiry?-5:120)),version:3);
  Trip trip(String status,int version)=>Trip(
    id:tripId,referenceNumber:'NU-REAL',riderId:riderId,
    rider:const TripParty(id:riderId,displayName:'راكب فعلي'),
    captainId:actor,captain:const TripParty(id:actor,displayName:'كابتن فعلي'),
    vehicle:const TripVehicle(make:'Nissan',model:'Sunny',color:'White',
      plate:'REAL-23',categoryName:'فئة فعلية',seats:4),
    paymentMethod:electronic&&collected?const PaymentMethod(id:'8434293b-ae71-4edc-b9fa-1b9348ae078f',
      kind:'wallet',label:'محفظة',enabled:true):cashMethod,timeline:[TripStatusEvent(status:'searching',occurredAt:now)],
    bookedAt:now,status:status,pickup:pickup,destination:address,quote:quote,
    paymentStatus:collected?'succeeded':'pending',version:version,updatedAt:now,
    pickupEtaSeconds:75,
    finalFare:status=='completed'?const Money(minorUnits:167500,currency:'YER'):null,
    completedAt:status=='completed'?now:null,
    actualDistanceMeters:status=='completed'?1850:null,
    actualDurationSeconds:status=='completed'?112:null);
  http.Response problem(String code,String title,int status)=>http.Response(
    jsonEncode(Problem(typeValue:'https://api.test/errors/$code',title:title,status:status,
      code:code,traceId:'test-trace').toJson()),status,
    headers:{'content-type':'application/problem+json; charset=utf-8'});
  final dialled=<String>[];
  /// Set before [start]: the phone's position, and the interval that comes with it.
  FakeGps? gps;
  int positions=0;
  Trip? current;
  late final deps=AppDependencies(role:'captain',enableCashCycle:true,enableSafety:callsEnabled,dial:(phone)async{dialled.add(phone);return true;},enableTripRatings:ratingsEnabled,
    captainLocationSource:gps,captainLocationPolicy:gps==null?null:policy,
    tripPollInterval:gps==null?null:const Duration(seconds:5),enableTripRecovery:gps!=null,
    cashConfirmationJournal:gps==null?null:MemoryCashJournal(),captainCommandJournal:gps==null?null:MemoryCommandJournal(),
    baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
    transport:MockClient((r) async {
      if(offline){lost++;throw http.ClientException('no network');}
      requests.add(r);
      if(r.url.path=='/api/v1/health')return jsonResponse(const {'status':'healthy'});
      expect(r.headers['authorization'],'Bearer access-token-verified');
      switch(r.url.path) {
        case '/api/v1/captains/me':
          expect(r.method,'GET');
          return jsonResponse(Captain(id:actor,fullName:'كابتن فعلي',phone:'+967777123456',
            status:'approved',availability:assigned&&!collected?'busy':'online',
            version:assigned?5:4).toJson());
        case '/api/v1/trips':
          return jsonResponse(const TripPage(items:[]).toJson());
        case '/api/v1/captains/me/location':
          positions++;
          return http.Response('',204);
        case '/api/v1/offers':
          expect(r.method,'GET');
          expect(r.url.queryParameters['limit'],'100');
          listCalls++;
          return jsonResponse(TripOfferPage(items:empty||rejected?[]:[offered]).toJson());
        case '/api/v1/offers/$offerId/reject':
          expect(r.method,'POST');expect(r.headers['if-match'],'"3"');
          expect(jsonDecode(r.body),{'reasonCode':'distance_too_far'});
          rejectKeys.add(r.headers['idempotency-key']!);
          if(rejectKeys.length==1)return http.Response('network unavailable',503);
          rejected=true;
          return http.Response('',204);
        case '/api/v1/offers/$offerId/accept':
          expect(r.method,'POST');expect(r.headers['if-match'],'"3"');
          acceptKeys.add(r.headers['idempotency-key']!);
          if(withdrawn){empty=true;return problem('state_conflict','لم يعد الطلب متاحًا',409);}
          if(loseAccept&&acceptKeys.length==1)return http.Response('lost response',503);
          assigned=true;
          return jsonResponse((current=trip('assigned',2)).toJson());
        case '/api/v1/trips/$tripId/actions':
          final action=TripAction.fromJson(jsonDecode(r.body) as Map<String,dynamic>);
          actions.add(action.action);
          transitionKeys.add(r.headers['idempotency-key']!);
          switch(action.action) {
            case 'arrive':
              expect(r.headers['if-match'],'"2"');
              return jsonResponse((current=trip('arrived',3)).toJson());
            case 'start':
              expect(r.headers['if-match'],'"3"');
              if(action.startCode=='111111') {
                wrongCode=true;
                return problem('start_code_invalid','رمز غير صحيح',409);
              }
              expect(action.startCode,'628194');
              return jsonResponse((current=trip('inProgress',4)).toJson());
            case 'complete':
              expect(r.headers['if-match'],'"4"');
              return jsonResponse((current=trip('completed',5)).toJson());
          }
          throw StateError('Unexpected transition');
        case '/api/v1/trips/$tripId':
          return jsonResponse(current!.toJson());
        case '/api/v1/trips/$tripId/contact':
          expect(jsonDecode(r.body),{'party':'rider'});
          return jsonResponse(ContactSession(contactUri:'tel:+967770000001',expiresAt:now).toJson());
        case '/api/v1/trips/$tripId/rating':
          expect(r.method,'POST');expect(collected,isTrue);
          expect(jsonDecode(r.body),{'score':3});
          ratingKeys.add(r.headers['idempotency-key']!);
          return jsonResponse(RatingReceipt(tripId:tripId,score:3).toJson());
        case '/api/v1/captains/me/ratings':
          expect(r.method,'GET');expect(r.url.queryParameters['limit'],'3');
          return jsonResponse(ReceivedRatingPage(items:[ReceivedRating(
            id:'99999999-9999-4999-8999-999999999999',tripId:tripId,
            score:2,createdAt:now,comment:'ملاحظة فعلية')]).toJson());
        case '/api/v1/trips/$tripId/cash-confirmation':
          expect(r.method,'POST');expect(r.headers['if-match'],'"5"');
          cashCalls++;
          if(electronic)return problem('payment_pending','الراكب يدفع إلكترونيًا الآن',409);
          collected=true;
          return jsonResponse(TripCashConfirmation(tripId:tripId,
            amount:const Money(minorUnits:167500,currency:'YER'),confirmedAt:now).toJson());
        default: throw StateError('Unexpected request: ${r.method} ${r.url.path}');
      }
    }));
  Future<void> start(WidgetTester tester) async {
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,
      start:44,home:1,dependencies:deps));
    for(var i=0;i<60 && find.text('متاح الآن').evaluate().isEmpty;i++) {
      await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
      await tester.pump(const Duration(milliseconds:20));
    }
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('screen-1')),findsOneWidget);
    expect(find.text('متاح الآن'),findsOneWidget);
  }
}

void main() {
  testWidgets('original captain offer and rejection show actual values and replay one rejection',
      (tester) async {
    final f=DispatchFixture()..empty=true;
    await f.start(tester);
    await tapKey(tester,'captain-01-fig-19:2126');
    expect(find.byKey(const ValueKey('screen-2')),findsNothing);
    f.empty=false;f.expiry=true;
    await tapKey(tester,'captain-01-fig-19:2126');
    expect(find.byKey(const ValueKey('screen-2')),findsNothing);
    f.expiry=false;
    await tapKey(tester,'captain-01-fig-19:2126');
    expect(find.byKey(const ValueKey('screen-2')),findsOneWidget);
    expect(find.text('نقطة التقاء فعلية'),findsOneWidget);
    expect(find.text('1,340.50 ر.ي'),findsOneWidget);
    expect(find.text('YER 1,250'),findsNothing);
    await tapKey(tester,'captain-02-fig-32:2696');
    expect(find.byKey(const ValueKey('screen-52')),findsOneWidget);
    await tapKey(tester,'captain-52-fig-32:2762');
    expect(f.rejectKeys,isEmpty);
    await tapKey(tester,'captain-52-local-2-None-20-120');
    await tapKey(tester,'captain-52-fig-32:2762');
    expect(find.byKey(const ValueKey('screen-52')),findsOneWidget);
    expect(f.rejectKeys,hasLength(1));
    await tapKey(tester,'captain-52-fig-32:2762');
    expect(find.byKey(const ValueKey('screen-1')),findsOneWidget);
    expect(f.rejectKeys,hasLength(2));expect(f.rejectKeys[0],f.rejectKeys[1]);
    expect(f.acceptKeys,isEmpty);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original captain accepts once then arrives, verifies six digit code, completes and confirms cash',
      (tester) async {
    final f=DispatchFixture();
    await f.start(tester);
    await tapKey(tester,'captain-01-local-5-2-125-144');
    expect(find.byKey(const ValueKey('screen-2')),findsOneWidget);
    await tapKey(tester,'captain-02-fig-19:2128');
    expect(find.byKey(const ValueKey('screen-2')),findsOneWidget);
    expect(f.acceptKeys,hasLength(1));
    await tapKey(tester,'captain-02-fig-19:2128');
    expect(find.byKey(const ValueKey('screen-3')),findsOneWidget);
    expect(f.acceptKeys,hasLength(2));expect(f.acceptKeys[0],f.acceptKeys[1]);
    expect(find.text('راكب فعلي'),findsOneWidget);
    expect(find.text('أحمد محمد'),findsNothing);
    await tapKey(tester,'captain-03-fig-19:2132');
    expect(find.byKey(const ValueKey('screen-4')),findsOneWidget);
    await tapKey(tester,'captain-04-fig-19:2134');
    expect(find.byKey(const ValueKey('screen-5')),findsOneWidget);
    await tapKey(tester,'captain-05-fig-19:2136');
    expect(f.actions,['arrive']);
    final input=find.byKey(const ValueKey('design-field-trip-start-input'));
    await tester.enterText(input,'111111');
    await tapKey(tester,'captain-05-fig-19:2136');
    expect(find.byKey(const ValueKey('screen-5')),findsOneWidget);
    expect(f.wrongCode,isTrue);
    expect(tester.widget<TextField>(input).enabled,isTrue);
    expect(tester.widget<TextField>(input).controller!.text,isEmpty);
    expect(find.text('رمز غير صحيح'),findsOneWidget);

    // From the second wrong code the original 42 offers help, and leads back to the empty field.
    await tester.enterText(input,'111111');
    await tapKey(tester,'captain-05-fig-19:2136');
    expect(find.byKey(const ValueKey('screen-42')),findsOneWidget);
    expect(find.byType(SnackBar),findsNothing);
    await tapKey(tester,'captain-42-fig-32:2744');
    expect(find.byKey(const ValueKey('screen-5')),findsOneWidget);
    expect(tester.widget<TextField>(input).controller!.text,isEmpty);

    await tester.enterText(input,'628194');
    await tapKey(tester,'captain-05-fig-19:2136');
    expect(find.byKey(const ValueKey('screen-6')),findsOneWidget);
    expect(f.transitionKeys.sublist(1).toSet(),hasLength(3));
    await tapKey(tester,'captain-06-fig-19:2138');
    expect(find.byKey(const ValueKey('screen-7')),findsOneWidget);
    expect(find.text('1,675 ر.ي'),findsOneWidget);
    expect(find.text('YER 150'),findsNothing);
    expect(f.cashCalls,0);
    await tapKey(tester,'captain-07-fig-19:2140');
    expect(find.byKey(const ValueKey('screen-1')),findsOneWidget);
    expect(f.cashCalls,1);expect(f.collected,isTrue);
    expect(f.actions,['arrive','start','start','start','complete']);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('an app opened again while online sends its position, and an offer opens by itself',(tester) async {
    final gps=FakeGps()..permitted=true;
    final f=DispatchFixture()..gps=gps..empty=true;
    await f.start(tester);
    Future<void> seconds(int count) async {
      for(var i=0;i<count*2;i++) {
        await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:5)));
        await tester.pump(const Duration(milliseconds:500));
      }
    }
    // Nobody pressed anything: the captain was working when the app was closed.
    await seconds(2);
    expect(gps.permissionCalls,1);expect(f.positions,greaterThan(0));
    await seconds(6);
    // Quiet while there is nothing to offer.
    expect(f.listCalls,greaterThan(0));
    expect(find.byKey(const ValueKey('screen-1')),findsOneWidget);
    expect(find.byType(SnackBar),findsNothing);
    f.empty=false;
    await seconds(6);
    expect(find.byKey(const ValueKey('screen-2')),findsOneWidget);
    expect(find.text('نقطة التقاء فعلية'),findsOneWidget);
    expect(f.acceptKeys,isEmpty);
    // The position is held still while the offer is in front: moving it would withdraw the offer.
    final sent=f.positions;
    await seconds(12);
    expect(f.positions,sent);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a captain who loses an offer stays visible, and the next one opens by itself',(tester) async {
    final f=DispatchFixture()..gps=(FakeGps()..permitted=true)..withdrawn=true;
    await f.start(tester);
    Future<void> seconds(int count) async {
      for(var i=0;i<count*2;i++) {
        await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:5)));
        await tester.pump(const Duration(milliseconds:500));
      }
    }
    await seconds(8);
    expect(find.byKey(const ValueKey('screen-2')),findsOneWidget);
    await tapKey(tester,'captain-02-fig-19:2128');
    await seconds(2);
    expect(find.byKey(const ValueKey('screen-38')),findsOneWidget);
    final sent=f.positions;
    await seconds(20);
    expect(f.positions,greaterThan(sent));
    f.empty=false;
    await seconds(8);
    expect(find.byKey(const ValueKey('screen-2')),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a second press while the position is read sends nothing and reports no failure',(tester) async {
    final gps=FakeGps()..permitted=true;
    final f=DispatchFixture()..gps=gps..loseAccept=false;
    await f.start(tester);
    Future<void> pause([int count=12]) async {
      for(var i=0;i<count;i++) {
        await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:5)));
        await tester.pump(const Duration(milliseconds:100));
      }
    }
    for(var i=0;i<20&&find.byKey(const ValueKey('screen-2')).evaluate().isEmpty;i++) {await pause(5);}
    await tester.tap(find.byKey(const ValueKey('captain-02-fig-19:2128')));await pause();
    await tester.tap(find.byKey(const ValueKey('captain-03-fig-19:2132')));await pause();
    await tester.tap(find.byKey(const ValueKey('captain-04-fig-19:2134')));await pause();
    await tester.enterText(find.byKey(const ValueKey('design-field-trip-start-input')),'628194');
    final waiting=gps.deferred=Completer<LocationUpdate>(),start=find.byKey(const ValueKey('captain-05-fig-19:2136'));
    await tester.tap(start);await pause(3);
    await tester.tap(start,warnIfMissed:false);await pause(3);
    gps.deferred=null;waiting.complete(gps.observation());
    await pause(20);
    expect(find.byKey(const ValueKey('screen-6')),findsOneWidget);
    expect(find.text('تعذر تأكيد العملية'),findsNothing);
    expect(f.actions,['arrive','start']);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 03 calls the rider of the running trip',(tester) async {
    final f=DispatchFixture()..callsEnabled=true;
    await f.start(tester);
    await tapKey(tester,'captain-01-local-5-2-125-144');
    await tapKey(tester,'captain-02-fig-19:2128');
    await tapKey(tester,'captain-02-fig-19:2128');
    expect(find.byKey(const ValueKey('screen-3')),findsOneWidget);
    expect(find.text('اتصال بالراكب'),findsOneWidget);
    // The touch area lies on the painted row, not on the map above it.
    expect(tester.getRect(find.byKey(const ValueKey('safety-call-rider'))).contains(tester.getCenter(find.text('اتصال بالراكب'))),isTrue);
    await tester.pumpAndSettle(); // shot 3
    await tapKey(tester,'safety-call-rider');
    expect(f.dialled,['+967770000001']);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('captain rates only after actual cash confirmation in C28',
      (tester)async{
    final f=DispatchFixture()..ratingsEnabled=true..loseAccept=false;
    await f.start(tester);
    await tapKey(tester,'captain-01-local-5-2-125-144');
    await tapKey(tester,'captain-02-fig-19:2128');
    await tapKey(tester,'captain-03-fig-19:2132');
    await tapKey(tester,'captain-04-fig-19:2134');
    await tester.enterText(find.byKey(const ValueKey('design-field-trip-start-input')),'628194');
    await tapKey(tester,'captain-05-fig-19:2136');
    await tapKey(tester,'captain-06-fig-19:2138');
    expect(f.ratingKeys,isEmpty);expect(f.collected,isFalse);
    await tapKey(tester,'captain-07-fig-19:2140');
    expect(f.collected,isTrue);expect(find.byKey(const ValueKey('screen-28')),findsOneWidget);
    await tapKey(tester,'captain-28-fig-19:2142');
    expect(find.text('اختر عدد النجوم أولًا'),findsOneWidget);expect(f.ratingKeys,isEmpty);
    await tapKey(tester,'rating-star-3');
    await tapKey(tester,'captain-28-fig-19:2142');
    expect(f.ratingKeys,hasLength(1));
    expect(find.byKey(const ValueKey('screen-1')),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
  testWidgets('C50 uses real received ratings and no fictitious performance metrics',
      (tester)async{
    final f=DispatchFixture()..ratingsEnabled=true;
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));addTearDown(f.deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,
      start:44,home:53,dependencies:f.deps));
    await tester.pumpAndSettle();
    await tapKey(tester,'captain-53-fig-32:2684');
    expect(find.byKey(const ValueKey('screen-11')),findsOneWidget);
    expect(find.text('4.92'),findsNothing);
    expect(find.text('94%'),findsNothing);
    await tapKey(tester,'captain-11-fig-32:2714');
    for(var i=0;i<60&&find.text('ملاحظة فعلية').evaluate().isEmpty;i++){
      await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
      await tester.pump(const Duration(milliseconds:20));
    }
    expect(find.byKey(const ValueKey('screen-50')),findsOneWidget);
    expect(find.text('★★☆☆☆'),findsOneWidget);
    expect(find.text('ملاحظة فعلية'),findsOneWidget);
    expect(find.text('رحلة ممتازة'),findsNothing);
    expect(find.text('قيادة جيدة'),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  Future<void> pause(WidgetTester tester,int seconds)async{
    for(var i=0;i<seconds*2;i++) {
      await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:10)));
      await tester.pump(const Duration(milliseconds:500));
    }
  }

  testWidgets('cash refused during an electronic payment is not left open, and the paid trip opens the rating',(tester)async{
    final f=DispatchFixture()..gps=(FakeGps()..permitted=true)..loseAccept=false..ratingsEnabled=true..electronic=true;
    await f.start(tester);
    for(var i=0;i<20&&find.byKey(const ValueKey('screen-2')).evaluate().isEmpty;i++) {await pause(tester,1);}
    await tapKey(tester,'captain-02-fig-19:2128');
    await tapKey(tester,'captain-03-fig-19:2132');
    await tapKey(tester,'captain-04-fig-19:2134');
    await tester.enterText(find.byKey(const ValueKey('design-field-trip-start-input')),'628194');
    await tapKey(tester,'captain-05-fig-19:2136');
    await tapKey(tester,'captain-06-fig-19:2138');
    expect(find.byKey(const ValueKey('screen-7')),findsOneWidget);
    await tapKey(tester,'captain-07-fig-19:2140');
    expect(f.cashCalls,1);expect(find.byKey(const ValueKey('screen-7')),findsOneWidget);
    // The refusal ends the cash command: the trip is read again without being sent twice.
    f.collected=true;f.current=f.trip('completed',6);
    for(var i=0;i<20&&find.byKey(const ValueKey('screen-28')).evaluate().isEmpty;i++) {await pause(tester,1);}
    expect(find.byKey(const ValueKey('screen-28')),findsOneWidget);
    expect(f.cashCalls,1);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('an outage opens original 22 over the home screen, and it closes by itself',(tester)async{
    final started=DateTime.now();
    var ahead=Duration.zero;
    appClock=Clock(()=>started.add(ahead));
    addTearDown(()=>appClock=const Clock());
    final gps=FakeGps()..permitted=true;
    final f=DispatchFixture()..gps=gps..empty=true;
    await f.start(tester);
    bool shows(int screen)=>find.byKey(ValueKey('screen-$screen')).evaluate().isNotEmpty;
    Future<void> until(bool Function() ready)async{
      for(var i=0;i<60&&!ready();i++) {gps.ahead=ahead+=const Duration(seconds:1);await pause(tester,1);}
      expect(ready(),isTrue);
    }
    f.offline=true;await until(()=>f.lost>=1);expect(shows(22),isFalse);
    await until(()=>shows(22));
    f.offline=false;await until(()=>!shows(22));
    await tester.pump(const Duration(seconds:1));
    expect(shows(1),isTrue);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
