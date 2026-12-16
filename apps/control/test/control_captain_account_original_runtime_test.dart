import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,jsonResponse,tapKey;
import 'control_trip_original_runtime_test.dart' show controlSession,ready;

const captainId='c1000000-1111-4111-8111-111111111111';
Finder screen(int n)=>find.byKey(ValueKey('screen-$n'));

void main(){
  late List<http.Request> sent;
  late String status;
  var version=3,lose=false;
  Captain captain()=>Captain(id:captainId,fullName:'كابتن حقيقي',phone:'+967700000001',status:status,availability:'offline',version:version);
  Future<void> open(WidgetTester tester,{bool allowed=true})async{
    sent=[];version=3;
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'control',enableControlCaptains:true,documentKindLabels:const {'id':'الهوية الشخصية'},suspensionReasons:const {'misconduct':'سلوك غير لائق'},
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=controlSession(['cap-01.listCaptains','cap-01.getCaptainById',
        if(allowed)'id-02.changeCaptainAccount']),
      transport:MockClient((r)async{
        if(r.method=='GET'){
          if(r.url.path=='/api/v1/captains')return jsonResponse(CaptainPage(items:r.url.queryParameters['status']==status?[captain()]:[]).toJson());
          return jsonResponse(CaptainAdminSummary(captain:captain()).toJson());
        }
        expect(r.url.path,'/api/v1/captains/$captainId/account-actions');
        sent.add(r);
        if(lose){lose=false;throw http.ClientException('lost');}
        status=(jsonDecode(r.body) as Map)['action']=='suspend'?'suspended':'approved';version++;
        return jsonResponse(captain().toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:26,dependencies:deps));
    await ready(tester,screen(26));
    await tapKey(tester,'control-26-fig-19:2368');
    await ready(tester,screen(6));
  }
  Future<void> choose(WidgetTester tester,String action,String option)async{
    await tapKey(tester,action);
    await ready(tester,find.widgetWithText(ListTile,option));
    await tester.tap(find.widgetWithText(ListTile,option));await tester.pumpAndSettle();
  }

  testWidgets('original 39 and 48 suspend one captain once after review',(tester)async{
    status='approved';
    await open(tester);
    await tapKey(tester,'control-06-fig-32:2820');
    await ready(tester,find.text('كابتن حقيقي'));
    expect(find.text('الكباتن النشطون'),findsOneWidget);
    await tapKey(tester,'control-67-fig-32:2938');await ready(tester,screen(7));
    version=9; // Duty changed after the list was read.
    await tapKey(tester,'control-07-fig-19:2248');await ready(tester,screen(39));
    expect(find.text('سامي علي • C-1042'),findsNothing);
    await tapKey(tester,'control-39-local-1-48-20-754');
    expect(screen(48),findsNothing);
    await choose(tester,'control-39-reason','سلوك غير لائق');
    await choose(tester,'control-39-period','7 أيام');
    await tester.enterText(find.byKey(const ValueKey('design-field-control-account-notes')),'شكوى موثقة');
    await tapKey(tester,'control-39-local-1-48-20-754');await ready(tester,screen(48));
    for(final text in ['تعليق حساب كابتن','كابتن حقيقي','المدة','7 أيام','سلوك غير لائق'])expect(find.text(text),findsOneWidget);
    expect(find.text('YER 12,000'),findsNothing);expect(sent,isEmpty);
    lose=true;
    await tapKey(tester,'control-48-fig-32:2890');
    expect(screen(48),findsOneWidget);
    await tapKey(tester,'control-48-fig-32:2890');await ready(tester,screen(55));
    expect(sent,hasLength(2));
    expect(sent[0].headers['idempotency-key'],sent[1].headers['idempotency-key']);
    expect(sent[0].body,sent[1].body);expect(sent[1].headers['if-match'],'"9"');
    final body=jsonDecode(sent[1].body) as Map;
    expect([body['action'],body['reasonCode'],body['notes']],['suspend','misconduct','شكوى موثقة']);
    final length=DateTime.parse(body['until'] as String).difference(DateTime.now().toUtc());
    expect(length.inHours,inInclusiveRange(166,168));
    await tapKey(tester,'control-55-fig-32:2986');await ready(tester,screen(7));
    expect(find.text('موقوف'),findsOneWidget);expect(find.text('إعادة تفعيل الحساب'),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 06 lists suspended captains and restores one',(tester)async{
    status='suspended';
    await open(tester);
    await tapKey(tester,'control-06-fig-19:2234');
    await ready(tester,find.text('كابتن حقيقي'));
    expect(find.text('الحسابات الموقوفة'),findsOneWidget);
    await tapKey(tester,'control-67-fig-32:2938');await ready(tester,screen(7));
    await tapKey(tester,'control-07-fig-19:2248');await ready(tester,screen(39));
    expect(find.text('إعادة تفعيل حساب الكابتن'),findsOneWidget);
    expect(find.byKey(const ValueKey('control-39-reason')),findsNothing);
    await tapKey(tester,'control-39-local-1-48-20-754');await ready(tester,screen(48));
    await tapKey(tester,'control-48-fig-32:2890');await ready(tester,screen(55));
    expect(jsonDecode(sent.single.body),{'action':'reactivate','reasonCode':'review_completed'});
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('without the permission nothing opens',(tester)async{
    status='approved';
    await open(tester,allowed:false);
    await tapKey(tester,'control-06-fig-32:2820');
    await ready(tester,find.text('كابتن حقيقي'));
    await tapKey(tester,'control-67-fig-32:2938');await ready(tester,screen(7));
    await tapKey(tester,'control-07-fig-19:2248');
    expect(screen(39),findsNothing);expect(sent,isEmpty);
    await tester.pumpWidget(const SizedBox());
  });
}
