import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,session,jsonResponse;
import 'dispatch_original_runtime_test.dart' show DispatchFixture,tripId;

void main(){
  for(final status in ['assigned','completed']){
    testWidgets('captain restores $status from actual owner collection',(tester) async{
      await tester.binding.setSurfaceSize(const Size(390,844));
      addTearDown(()=>tester.binding.setSurfaceSize(null));
      final fixture=DispatchFixture();
      final trip=fixture.trip(status,status=='assigned'?2:5);
      var reads=0;
      final deps=AppDependencies(role:'captain',enableCashCycle:true,enableTripRecovery:true,
        baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
        transport:MockClient((r)async{
          expect(r.method,'GET');
          expect(r.headers['authorization'],'Bearer access-token-verified');
          if(r.url.path=='/api/v1/trips'){
            return jsonResponse(TripPage(items:r.url.queryParameters['status']==status?[trip]:[]).toJson());
          }
          if(r.url.path=='/api/v1/trips/$tripId'){
            reads++;return jsonResponse(trip.toJson());
          }
          throw StateError('Unexpected request ${r.url.path}');
        }));
      addTearDown(deps.dispose);
      await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:deps));
      final target=status=='assigned'?'screen-3':'screen-7';
      for(var i=0;i<100&&find.byKey(ValueKey(target)).evaluate().isEmpty;i++){
        await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
        await tester.pump(const Duration(milliseconds:20));
      }
      await tester.pumpAndSettle();
      expect(find.byKey(ValueKey(target)),findsOneWidget);expect(reads,1);
      expect(tester.takeException(),isNull);
      await tester.pumpWidget(const SizedBox());
    });
  }
}
