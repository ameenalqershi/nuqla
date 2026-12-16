import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,actor,session,jsonResponse,address;
import 'cancellation_receipt_original_runtime_test.dart' show CashFixture,pickup,method,economy,taxi,family,tripId;

final class MemoryJournal implements BookingJournal {
  final values=<String,PendingBooking>{};
  @override
  Future<PendingBooking?> read(String actor) async=>values[actor];
  @override
  Future<void> write(String actor,PendingBooking value) async{values[actor]=value;}
  @override
  Future<void> clear(String actor) async{values.remove(actor);}
}

void main(){
  for(final replay in [false,true]){
    testWidgets('restores original rider trip, pending booking replay=$replay',(tester) async{
      await tester.binding.setSurfaceSize(const Size(390,844));
      addTearDown(()=>tester.binding.setSurfaceSize(null));
      final f=CashFixture(),journal=MemoryJournal();
      final request=BookingRequest(quoteId:f.quote.id,paymentMethodId:method.id,
        pickup:pickup,destination:address);
      const key='persisted-exact-booking-key';
      if(replay)journal.values[actor]=PendingBooking(request,key);
      var writes=0,reads=0;
      final deps=AppDependencies(role:'rider',enableCashCycle:true,enableTripRecovery:true,
        bookingJournal:journal,baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
        riderFareQualification:RiderFareQualification(economyCategoryId:economy,taxiCategoryId:taxi,
          familyCategoryId:family,confirmedPickup:(_) async=>pickup),
        transport:MockClient((r)async{
          expect(r.headers['authorization'],'Bearer access-token-verified');
          if(r.url.path=='/api/v1/me/places')return jsonResponse({'items':[]});
          if(r.url.path=='/api/v1/trips'){
            if(r.method=='POST'){
              expect(replay,isTrue);expect(r.headers['idempotency-key'],key);
              expect(jsonDecode(r.body),request.toJson());writes++;
              return jsonResponse(f.trip('searching',1).toJson());
            }
            return jsonResponse(TripPage(items:r.url.queryParameters['status']=='searching'?[f.trip('searching',1)]:[]).toJson());
          }
          if(r.url.path=='/api/v1/trips/$tripId'){
            reads++;return jsonResponse(f.trip('searching',1).toJson());
          }
          throw StateError('Unexpected request ${r.url.path}');
        }));
      addTearDown(deps.dispose);
      await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
      for(var i=0;i<100&&find.byKey(const ValueKey('screen-32')).evaluate().isEmpty;i++){
        await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
        await tester.pump(const Duration(milliseconds:20));
      }
      await tester.pumpAndSettle();
      expect(find.byKey(const ValueKey('screen-32')),findsOneWidget);
      expect(writes,replay?1:0);expect(reads,1);expect(journal.values,isEmpty);
      expect(tester.takeException(),isNull);
      await tester.pumpWidget(const SizedBox());
    });
  }
}
