import 'package:nuqla_app/src/staff/audit_log_controller.dart';
import 'dart:convert';
import 'package:http/http.dart' as http;
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
// ignore: implementation_imports
import 'package:nuqla_app/src/staff/audit_log_controller.dart' show auditTime;
import 'package:nuqla_control/navigation_registry.dart';
import 'control_trip_original_runtime_test.dart' show controlSession,ready;
import 'original_runtime_test.dart' show MemoryVault,jsonResponse,tapKey;

String id(int n)=>'${'$n'*8}-1111-4111-8111-111111111111';
AuditEvent event(int n,String action)=>AuditEvent(id:id(n),actorId:id(9),action:action,resourceType:'x',
  occurredAt:DateTime.utc(2026,1,n,22,15),correlationId:'c$n',actorDisplayName:'هدى علي');

void main(){
  var cityOnly=false;
  Future<List<String>> open(WidgetTester tester,List<String> permissions)async{
    final reads=<String>[];
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'control',enableStaffAccess:true,baseUri:Uri.parse('https://api.test'),
      vault:MemoryVault()..value=controlSession(permissions),
      transport:MockClient((r)async{
        final path=r.url.path.replaceFirst('/api/v1','');
        reads.add('$path?${r.url.query}');
        if(path=='/audit'){
          if(cityOnly)return http.Response.bytes(utf8.encode(jsonEncode({'type':'https://httpstatuses.com/403','title':'ليست لديك صلاحية لهذا الإجراء','status':403,'code':'forbidden','traceId':'t'})),403,headers:{'content-type':'application/problem+json'});
          return jsonResponse(r.url.queryParameters['cursor']==null?
            AuditEventPage(items:[event(4,'role.update'),event(3,'settlement.approve'),event(2,'captain.approve'),event(2,'zone.create')],nextCursor:'n').toJson():
            AuditEventPage(items:[event(1,'tariff.update')]).toJson());
        }
        return jsonResponse(AuditDetail(event:event(4,'role.update'),actorDisplayName:'هدى علي',
          previousValue:'المحاسب: a.one',newValue:'المحاسب: a.one, b.two, c.three').toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:26,dependencies:deps));
    await ready(tester,find.byKey(const ValueKey('screen-26')));
    await tapKey(tester,'control-26-fig-19:2380');
    await ready(tester,find.byKey(const ValueKey('screen-24')));
    return reads;
  }

  testWidgets('original 24 pages real events and 75 shows one exactly',(tester)async{
    final reads=await open(tester,const ['adm-02.listAudit','adm-02.getAuditDetail']);
    await ready(tester,find.text('اعتماد كابتن'));
    for(final sample in ['تعديل سعر اقتصادي','المدير • 10:15','تعليق حساب كابتن'])expect(find.text(sample),findsNothing);
    // 22:15 UTC is already the next day in Yemen.
    expect(find.text('هدى علي • ${auditTime(DateTime.utc(2026,1,4,22,15))}'),findsOneWidget);
    expect(auditTime(DateTime.utc(2026,1,4,22,15),now:DateTime.utc(2026,3)),'5 يناير • 01:15');
    await tester.fling(find.byKey(const ValueKey('screen-24')),const Offset(0,-200),1000);
    await ready(tester,find.text('تعديل سعر'));
    expect(find.text('اعتماد كابتن'),findsNothing);
    await tester.fling(find.byKey(const ValueKey('screen-24')),const Offset(0,200),1000);
    await ready(tester,find.text('تغيير الصلاحيات'));
    await tapKey(tester,'control-24-fig-32:2870');
    await ready(tester,find.text('المحاسب • 3 صلاحية'));
    expect(find.text('المحاسب • 1 صلاحية'),findsOneWidget);
    expect(find.text('180 ر.ي / كم'),findsNothing);
    expect(reads.last,startsWith('/audit/${id(4)}'));
    await tapKey(tester,'control-75-value-after');
    await ready(tester,find.textContaining('a.one, b.two, c.three'));
    await tester.tap(find.text('إغلاق'));await tester.pumpAndSettle();
    await tapKey(tester,'control-75-fig-32:2964');
    await ready(tester,find.byKey(const ValueKey('screen-24')));
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('without permission the log stays closed and shows no sample rows',(tester)async{
    final reads=await open(tester,const []);
    expect(find.text('سجل التدقيق غير متاح'),findsOneWidget);
    expect(find.text('اعتماد تسوية'),findsNothing);
    await tapKey(tester,'control-24-fig-32:2870');
    expect(find.byKey(const ValueKey('screen-24')),findsOneWidget);
    expect(find.text('سجل التدقيق خارج صلاحيات دورك'),findsOneWidget);
    expect(reads.where((r)=>r.startsWith('/audit')),isEmpty);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('staff of one city are told the log is for staff over every city',(tester)async{
    cityOnly=true;addTearDown(()=>cityOnly=false);
    await open(tester,const ['adm-02.listAudit','adm-02.getAuditDetail']);
    await ready(tester,find.text('سجل التدقيق خارج نطاقك'));
    expect(find.text('سجل التدقيق متاح لمن يدير كل المدن فقط'),findsOneWidget);
    await tester.pump(const Duration(seconds:5));await tester.pumpAndSettle();
    await tapKey(tester,'control-24-fig-32:2870');
    // The press asks again and says why it still cannot show the log.
    expect(find.text('سجل التدقيق متاح لمن يدير كل المدن فقط'),findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  test('a changed setting is named in the log',(){
    AuditEvent of(String action,String type)=>AuditEvent(id:id(1),actorId:id(9),action:action,resourceType:type,occurredAt:DateTime.utc(2026),correlationId:'c',actorDisplayName:'سالم');
    expect(auditTitle(of('setting.update','trip.arrival_meters')),'تعديل إعداد: أبعد مسافة لتأكيد الوصول');
    expect(auditTitle(of('setting.update','later.key')),'تعديل إعداد');
    expect(auditTitle(of('role.update','trip.arrival_meters')),'تغيير الصلاحيات');
  });
}
