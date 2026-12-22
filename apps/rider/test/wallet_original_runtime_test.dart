import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';

const actor='11111111-1111-4111-8111-111111111111';
const posting='22222222-2222-4222-8222-222222222222';
class _Vault implements SessionVault {
  _Vault(this.value);
  Session? value;
  @override Future<Session?> read()async=>value;
  @override Future<void> write(Session s)async{value=s;}
  @override Future<void> clear()async{value=null;}
}
Future<void> until(WidgetTester tester,bool Function() ready)async{
  for(var i=0;i<60;i++){
    await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
    await tester.pump(const Duration(milliseconds:20));
    if(ready())return;
  }
  fail('Original wallet state not reached');
}

void main(){
  testWidgets('original rider wallet renders owned balance and history without sample receipts',(tester)async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final now=DateTime.now().toUtc();
    final session=Session(accessToken:'wallet-live-token',refreshToken:'refresh',
      expiresAt:now.add(const Duration(hours:1)),actorId:actor,role:'rider',permissions:const []);
    final calls=<String>[];
    final deps=AppDependencies(role:'rider',baseUri:Uri.parse('https://api.test'),vault:_Vault(session),
      transport:MockClient((r)async{
        calls.add('${r.method} ${r.url.path}');
        expect(r.headers['authorization'],'Bearer wallet-live-token');
        if(r.url.path=='/api/v1/auth/logout')return http.Response('',204);
        expect(r.method,'GET');
        final Map<String,dynamic> body;
        if(r.url.path=='/api/v1/wallet'){
          body=Wallet(id:actor,available:const Money(minorUnits:12345,currency:'YER'),
            held:const Money(minorUnits:200,currency:'YER'),version:2,updatedAt:now).toJson();
        }else{
          expect(r.url.path,'/api/v1/wallet/entries');
          expect(r.url.queryParameters['limit'],'4');
          body=LedgerEntryPage(items:[LedgerEntry(id:posting,
            amount:const Money(minorUnits:12345,currency:'YER'),direction:'credit',kind:'funding',
            referenceId:actor,occurredAt:now)]).toJson();
        }
        return http.Response(jsonEncode(body),200,headers:{'content-type':'application/json; charset=utf-8'});
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:31,dependencies:deps));
    await until(tester,()=>find.byKey(const ValueKey('screen-31')).evaluate().isNotEmpty);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('rider-31-fig-19:1992')));
    await until(tester,()=>find.text('123.45 ر.ي').evaluate().isNotEmpty);
    expect(find.byKey(const ValueKey('screen-7')),findsOneWidget);
    expect(find.text('YER 25,000'),findsNothing);
    expect(find.text('محجوز: 2 ر.ي'),findsOneWidget);
    await tester.pumpAndSettle();
    await tester.runAsync(()async{
      await tester.tap(find.byKey(const ValueKey('rider-07-fig-19:2016')));
      await tester.pump();
      await Future<void>.delayed(const Duration(milliseconds:80));
    });
    await until(tester,()=>find.text('+ 123.45 ر.ي').evaluate().isNotEmpty);
    expect(find.byKey(const ValueKey('screen-24')),findsOneWidget);
    expect(find.text('شحن مؤكد'),findsOneWidget);
    expect(find.text('+ YER 5,000'),findsNothing);
    expect(calls,['GET /api/v1/wallet','GET /api/v1/wallet/entries']);
    await tester.runAsync(()async{await deps.auth.logout();});
    await tester.pumpAndSettle();
    expect(find.text('+ 123.45 ر.ي'),findsNothing);
    expect(calls.last,'POST /api/v1/auth/logout');
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('with payments on, the balance opens original 39, whose button returns to it',(tester)async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final now=DateTime.now().toUtc();
    final session=Session(accessToken:'wallet-live-token',refreshToken:'refresh',
      expiresAt:now.add(const Duration(hours:1)),actorId:actor,role:'rider',permissions:const []);
    final deps=AppDependencies(role:'rider',enablePayments:true,baseUri:Uri.parse('https://api.test'),vault:_Vault(session),
      transport:MockClient((r)async=>r.url.path=='/api/v1/wallet'
        ?http.Response(jsonEncode(Wallet(id:actor,available:const Money(minorUnits:12345,currency:'YER'),
            held:const Money(minorUnits:200,currency:'YER'),version:2,updatedAt:now).toJson()),200,
            headers:{'content-type':'application/json; charset=utf-8'})
        :http.Response('',503)));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:31,dependencies:deps));
    await until(tester,()=>find.byKey(const ValueKey('screen-31')).evaluate().isNotEmpty);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('rider-31-fig-19:1992')));
    await until(tester,()=>find.text('123.45 ر.ي').evaluate().isNotEmpty);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('rider-07-fig-19:2022')));
    await until(tester,()=>find.byKey(const ValueKey('screen-39')).evaluate().isNotEmpty);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('rider-39-fig-19:2112')));
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('screen-39')),findsNothing);
    expect(find.byKey(const ValueKey('screen-7')),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
