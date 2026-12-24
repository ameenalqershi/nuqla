import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,session,jsonResponse,tapKey;
import 'dispatch_original_runtime_test.dart' show DispatchFixture,tripId;
import 'trip_recovery_original_runtime_test.dart' show MemoryCashJournal,MemoryCommandJournal,waitFor;

void main(){
  for(final (withMoney,ran) in [(false,true),(true,true),(true,false)])testWidgets('C12 history and original C30 show owned fare and measurements ${!ran?'as a dash for a trip that did not run':withMoney?'with the stored commission':'without inventing commission'}',
      (tester)async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final f=DispatchFixture()..collected=true;
    final trip=ran?Trip.fromJson(f.trip('completed',6).toJson()
      ..['actualDistanceMeters']=2340..['actualDurationSeconds']=121):Trip.fromJson(f.trip('noShow',6).toJson()..remove('finalFare'));
    var pages=0,reads=0;
    final deps=AppDependencies(role:'captain',enableCashCycle:true,enableTripRecovery:true,
      enableTripHistory:true,enableSettlements:withMoney,enableSupport:withMoney,documentImages:({required bool camera})async=>null,cashConfirmationJournal:MemoryCashJournal(),captainCommandJournal:MemoryCommandJournal(),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        expect(r.method,'GET');expect(r.headers['authorization'],'Bearer access-token-verified');
        if(r.url.path=='/api/v1/trips'){
          if(r.url.queryParameters.containsKey('status'))return jsonResponse(TripPage(items:[]).toJson());
          pages++;expect(r.url.queryParameters['limit'],'3');
          return jsonResponse(TripPage(items:[trip]).toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId'){
          reads++;return jsonResponse(trip.toJson());
        }
        if(r.url.path=='/api/v1/trips/$tripId/financial-summary'){
          expect((withMoney,ran),(true,true));
          Money yer(int n)=>Money(minorUnits:n,currency:'YER');
          return jsonResponse(TripFinancialSummary(tripId:tripId,fare:yer(125000),commission:yer(15000),netEarnings:yer(110000),
            cashCollected:yer(0),distanceMeters:2340,durationSeconds:121).toJson());
        }
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:deps));
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-53')).evaluate().isNotEmpty);
    await tapKey(tester,'captain-53-fig-32:2680');
    await waitFor(tester,()=>find.byKey(const ValueKey('captain-12-fig-19:2164')).evaluate().isNotEmpty);
    expect(pages,1);expect(find.byKey(const ValueKey('captain-12-fig-19:2166')),findsNothing);
    expect(find.text('رحلة #1048'),findsNothing);
    await tapKey(tester,'captain-12-fig-19:2164');
    await waitFor(tester,()=>find.byKey(const ValueKey('screen-30')).evaluate().isNotEmpty);
    expect(reads,1);
    if(!ran){
      // Nothing was measured or earned: a dash, not "unavailable", which reads as a failure.
      expect(find.text('غير متاح'),findsNothing);
      expect(find.text('—'),findsNWidgets(4));
      await tester.pumpWidget(const SizedBox());
      return;
    }
    expect(find.text('2.3 كم • 3 دقائق'),findsOneWidget);
    expect(find.text('YER 150'),findsNothing);expect(find.text('YER 1,100'),findsNothing);
    if(withMoney)await waitFor(tester,()=>find.text('1,100 ر.ي').evaluate().isNotEmpty);
    expect(find.text('150 ر.ي'),withMoney?findsOneWidget:findsNothing);
    expect(find.text('غير متاح'),withMoney?findsNothing:findsNWidgets(2));
    expect(find.text('الإبلاغ عن مشكلة'),withMoney?findsOneWidget:findsNothing);
    expect(find.byKey(const ValueKey('captain-30-fig-19:2206')),withMoney?findsOneWidget:findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
