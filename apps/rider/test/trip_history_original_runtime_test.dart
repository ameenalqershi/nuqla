import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,session,jsonResponse,tapKey;
import 'cancellation_receipt_original_runtime_test.dart' show CashFixture,tripId;
import 'trip_recovery_original_runtime_test.dart' show MemoryJournal,MemoryCancellationJournal,untilScreen;

void main(){
  testWidgets('R26 real owned history detail and cash receipt do not mutate the active journey',
      (tester)async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=CashFixture();
    final trip=Trip.fromJson(f.trip('completed',5).toJson()..['paymentStatus']='succeeded');
    final cancelled=Trip.fromJson(f.trip('cancelled',3).toJson()
      ..['id']='99999999-9999-4999-8999-999999999999'
      ..['referenceNumber']='NU-CANCELLED'
      ..['bookedAt']=f.now.subtract(const Duration(days:1)).toIso8601String());
    var pages=0,details=0,receipts=0,foreign=true;
    final deps=AppDependencies(role:'rider',enableCashCycle:true,enableTripRecovery:true,
      enableTripHistory:true,bookingJournal:MemoryJournal(),cancellationJournal:MemoryCancellationJournal(),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        expect(r.method,'GET');expect(r.headers['authorization'],'Bearer access-token-verified');
        if(r.url.path=='/api/v1/me/places')return jsonResponse({'items':[]});
        if(r.url.path=='/api/v1/trips'){
          if(r.url.queryParameters.containsKey('status'))return jsonResponse(TripPage(items:[]).toJson());
          pages++;expect(r.url.queryParameters['limit'],'3');
          return jsonResponse(TripPage(items:[trip,cancelled]).toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId'){
          details++;
          if(foreign)return jsonResponse(cancelled.toJson());
          return jsonResponse(trip.toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId/receipt'){
          receipts++;
          return jsonResponse(TripReceipt(tripId:tripId,receiptNumber:'NU-HISTORY-RECEIPT',
            fare:trip.finalFare!,waitingFee:const Money(minorUnits:0,currency:'YER'),
            tip:const Money(minorUnits:0,currency:'YER'),discount:const Money(minorUnits:0,currency:'YER'),
            paid:trip.finalFare!,paymentMethod:trip.paymentMethod,issuedAt:f.now).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await untilScreen(tester,2);
    await tapKey(tester,'rider-02-fig-19:1980');
    await tapKey(tester,'rider-31-fig-19:1990');
    await untilScreen(tester,26);
    expect(pages,1);expect(find.text('مكتملة • 1,337.50 ر.ي'),findsOneWidget);
    expect(find.text('ملغاة'),findsOneWidget);
    expect(find.text('مديرية السبعين'),findsNothing);
    expect(find.byKey(const ValueKey('rider-26-fig-19:2100')),findsNothing);
    await tapKey(tester,'rider-26-fig-19:2096');
    expect(details,1);expect(find.byKey(const ValueKey('screen-9')),findsNothing);
    foreign=false;
    await tapKey(tester,'rider-26-fig-19:2096');
    await untilScreen(tester,9);
    expect(details,2);
    expect(find.byKey(const ValueKey('rider-09-fig-32:2560')),findsNothing);
    expect(find.byKey(const ValueKey('rider-09-local-3-37-195-675')),findsNothing);
    await tapKey(tester,'rider-09-fig-32:2558');
    await untilScreen(tester,56);
    expect(receipts,1);expect(find.text('فاتورة الرحلة NU-HISTORY-RECEIPT'),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('R48 a rider without any trip sees the empty history screen and can book from it',(tester)async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    var pages=0;
    final deps=AppDependencies(role:'rider',enableCashCycle:true,enableTripRecovery:true,
      enableTripHistory:true,bookingJournal:MemoryJournal(),cancellationJournal:MemoryCancellationJournal(),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        if(r.url.path=='/api/v1/me/places')return jsonResponse({'items':[]});
        if(r.url.path=='/api/v1/trips'){
          if(!r.url.queryParameters.containsKey('status'))pages++;
          return jsonResponse(TripPage(items:[]).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await untilScreen(tester,2);
    await tapKey(tester,'rider-02-fig-19:1980');
    await tapKey(tester,'rider-31-fig-19:1990');
    await untilScreen(tester,48);
    expect(pages,1);
    expect(find.byKey(const ValueKey('screen-26')),findsNothing);
    await tapKey(tester,'rider-48-fig-32:2588');
    await untilScreen(tester,2);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
