import 'package:nuqla_app/src/staff/audit_log_controller.dart';
import 'dart:convert';
import 'package:http/http.dart' as http;
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'control_trip_original_runtime_test.dart' show controlSession,ready;
import 'original_runtime_test.dart' show MemoryVault,jsonResponse,tapKey;

String id(int n)=>'${'$n'*8}-1111-4111-8111-111111111111';
AuditEvent event(int n,String action)=>AuditEvent(id:id(n),actorId:id(9),action:action,resourceType:'x',
  occurredAt:DateTime.utc(2026,1,n,22,15),correlationId:'c$n',actorDisplayName:'هدى علي');

/// Sixty events, newest first, as the server holds them.
final _actions=['role.update','settlement.approve','captain.approve','zone.create','tariff.update'];
final log=[for(var n=60;n>=1;n--)AuditEvent(id:id(n%9+1).replaceRange(0,4,n.toString().padLeft(4,'0')),actorId:id(9),
  action:_actions[n%5],resourceType:'x',occurredAt:DateTime.utc(2026,1,1).add(Duration(hours:n)),correlationId:'c$n',
  actorDisplayName:n.isEven?'هدى علي':'سالم ناصر')];

/// The server's reading of a query: words over the name or action, kinds as action domains, a cursor as an offset.
AuditEventPage served(Map<String,String> q){
  final words=q['query']?.toLowerCase(),named=q['queryActions']?.split(',')??const [],kinds=q['kinds']?.split(',');
  final hits=[for(final e in log)
    if((words==null||e.actorDisplayName.contains(words)||e.action.contains(words)||named.contains(e.action))&&
      (kinds==null||kinds.contains(e.action.split('.').first)))e];
  final from=int.parse(q['cursor']??'0'),limit=int.parse(q['limit']??'25'),to=(from+limit).clamp(0,hits.length);
  return AuditEventPage(items:hits.sublist(from,to),nextCursor:to<hits.length?'$to':null);
}

/// Lets the server answer, then waits for every spinner to stop.
Future<void> settle(WidgetTester tester)async{
  for(var i=0;i<100;i++){
    await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
    await tester.pump(const Duration(milliseconds:20));
    if(i>2&&find.byType(CircularProgressIndicator).evaluate().isEmpty)break;
  }
  await tester.pumpAndSettle();
}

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
          return jsonResponse(served(r.url.queryParameters).toJson());
        }
        final e=log.firstWhere((e)=>path.endsWith(e.id));
        return jsonResponse(AuditDetail(event:e,actorDisplayName:e.actorDisplayName,
          previousValue:'المحاسب: a.one',newValue:'المحاسب: a.one, b.two, c.three').toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:26,dependencies:deps));
    await ready(tester,find.byKey(const ValueKey('screen-26')));
    await tester.tap(find.byKey(const ValueKey('control-26-fig-19:2380')));
    await settle(tester);
    expect(find.byKey(const ValueKey('screen-24')),findsOneWidget);
    return reads;
  }
  final list=find.descendant(of:find.byKey(const ValueKey('audit-list')),matching:find.byType(Scrollable));
  List<String> audits(List<String> reads)=>[for(final r in reads)if(r.startsWith('/audit?'))r];
  Future<void> toEnd(WidgetTester tester)async{
    for(var i=0;i<40&&find.byKey(const ValueKey('audit-end')).evaluate().isEmpty;i++){
      await tester.drag(list,const Offset(0,-600));
      await settle(tester);
    }
  }
  Future<void> typed(WidgetTester tester,String text)async{
    await tester.enterText(find.byKey(const ValueKey('audit-search')),text);
    await tester.pump(const Duration(milliseconds:500));
    await settle(tester);
  }
  Future<void> press(WidgetTester tester,String key)async{
    await tester.tap(find.byKey(ValueKey(key)));
    await settle(tester);
  }

  testWidgets('original 24 scrolls through the whole log and 75 shows one exactly',(tester)async{
    final reads=await open(tester,const ['adm-02.listAudit','adm-02.getAuditDetail']);
    await ready(tester,find.byKey(ValueKey('audit-row-${log.first.id}')));
    for(final sample in ['تعديل سعر اقتصادي','المدير • 10:15','تعليق حساب كابتن']){expect(find.text(sample),findsNothing);}
    expect(audits(reads),['/audit?limit=25']);
    // 22:15 UTC is already the next day in Yemen.
    expect(auditTime(DateTime.utc(2026,1,4,22,15),now:DateTime.utc(2026,3)),'5 يناير • 01:15');
    expect(find.text('${log.first.actorDisplayName} • ${auditTime(log.first.occurredAt)}'),findsOneWidget);
    // Scrolling reads each next page once, until the last event and the end of the log.
    await toEnd(tester);
    expect(audits(reads),['/audit?limit=25','/audit?cursor=25&limit=25','/audit?cursor=50&limit=25']);
    expect(find.text('نهاية السجل • 60 حدثًا'),findsOneWidget);
    expect(find.byKey(ValueKey('audit-row-${log.last.id}')),findsOneWidget);
    // A drag on the list never turns the original pages.
    expect(find.byKey(const ValueKey('screen-24')),findsOneWidget);
    // The last change of permissions on record, among the last rows.
    expect(log[55].action,'role.update');
    await press(tester,'audit-row-${log[55].id}');
    expect(find.byKey(const ValueKey('screen-75')),findsOneWidget);
    await ready(tester,find.text('المحاسب • 3 صلاحية'));
    expect(reads.last,startsWith('/audit/${log[55].id}'));
    await tapKey(tester,'control-75-value-after');
    await ready(tester,find.textContaining('a.one, b.two, c.three'));
    await tester.tap(find.text('إغلاق'));await tester.pumpAndSettle();
    // Someone acts while the event is open.
    final opened=log[55].id,newer=AuditEvent(id:'0061${id(1).substring(4)}',actorId:id(9),action:'zone.create',resourceType:'x',
      occurredAt:DateTime.utc(2026,1,4),correlationId:'c61',actorDisplayName:'سالم ناصر');
    log.insert(0,newer);addTearDown(()=>log.remove(newer));
    await press(tester,'control-75-fig-32:2964');
    expect(find.byKey(const ValueKey('screen-24')),findsOneWidget);
    // Back on the list, the newer event comes in above, and the rows in view stay where they were.
    expect(audits(reads).length,4);expect(audits(reads).last,'/audit?limit=25');
    expect(find.byKey(ValueKey('audit-row-$opened')),findsOneWidget);
    expect(find.text('نهاية السجل • 61 حدثًا'),findsOneWidget);
    await tester.drag(list,const Offset(0,6000));await settle(tester);
    expect(find.byKey(ValueKey('audit-row-${newer.id}')),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('words and filters are asked of the server and can be cleared',(tester)async{
    final reads=await open(tester,const ['adm-02.listAudit','adm-02.getAuditDetail']);
    await ready(tester,find.byKey(ValueKey('audit-row-${log.first.id}')));
    await typed(tester,'سالم');
    expect(Uri.parse(audits(reads).last).queryParameters,{'limit':'25','query':'سالم'});
    expect(find.text('هدى علي • ${auditTime(log.first.occurredAt)}'),findsNothing);
    await toEnd(tester);
    expect(find.text('نهاية السجل • 30 حدثًا'),findsOneWidget);
    // An action is found by its Arabic name too.
    await typed(tester,'اعتماد كابتن');
    expect(Uri.parse(audits(reads).last).queryParameters['queryActions'],contains('captain.approve'));
    await press(tester,'audit-search-clear');
    expect(Uri.parse(audits(reads).last).queryParameters,{'limit':'25'});
    // The filter sheet narrows by kind and period, and its count shows on the button.
    await tester.tap(find.byKey(const ValueKey('audit-filter')));await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('audit-kind-5')));
    await tester.tap(find.byKey(const ValueKey('audit-period-week')));await tester.pump();
    await press(tester,'audit-filter-apply');
    final asked=Uri.parse(audits(reads).last).queryParameters;
    expect(asked['kinds'],'tariff,setting,dispatch,category,zone');
    expect(DateTime.parse(asked['from']!).isBefore(DateTime.now().toUtc()),isTrue);
    expect(find.text('التسعير والإعدادات • آخر 7 أيام'),findsOneWidget);
    expect(find.descendant(of:find.byKey(const ValueKey('audit-filter')),matching:find.text('2')),findsOneWidget);
    await toEnd(tester);
    expect(find.text('نهاية السجل • 24 حدثًا'),findsOneWidget);
    await press(tester,'audit-clear');
    expect(Uri.parse(audits(reads).last).queryParameters,{'limit':'25'});
    expect(find.byKey(const ValueKey('audit-summary')),findsNothing);
    // Nothing found says so and offers to start over.
    await typed(tester,'لا أحد');
    expect(find.text('لا توجد أحداث تطابق البحث أو التصفية'),findsOneWidget);
    await press(tester,'audit-message-action');
    expect(find.byKey(ValueKey('audit-row-${log.first.id}')),findsOneWidget);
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
    final reads=await open(tester,const ['adm-02.listAudit','adm-02.getAuditDetail']);
    await ready(tester,find.text('سجل التدقيق متاح لمن يدير كل المدن فقط'));
    // Trying again asks again and says why it still cannot show the log.
    await press(tester,'audit-message-action');
    expect(find.text('سجل التدقيق متاح لمن يدير كل المدن فقط'),findsOneWidget);
    expect(audits(reads).length,2);
    await tester.pumpWidget(const SizedBox());
  });

  test('a changed setting is named in the log',(){
    AuditEvent of(String action,String type)=>AuditEvent(id:id(1),actorId:id(9),action:action,resourceType:type,occurredAt:DateTime.utc(2026),correlationId:'c',actorDisplayName:'سالم');
    expect(auditTitle(of('setting.update','trip.arrival_meters')),'تعديل إعداد: أبعد مسافة لتأكيد الوصول');
    expect(auditTitle(of('setting.update','later.key')),'تعديل إعداد');
    expect(auditTitle(of('role.update','trip.arrival_meters')),'تغيير الصلاحيات');
  });

  test('periods are counted in Yemen days and actions are found by their Arabic names',(){
    const week=AuditQuery(period:AuditPeriod.week),today=AuditQuery(period:AuditPeriod.today);
    expect(today.span(DateTime.utc(2026,12,23,10)),(DateTime.utc(2026,12,22,21),null));
    // 22:00 UTC is already the next day in Yemen.
    expect(today.span(DateTime.utc(2026,12,23,22)),(DateTime.utc(2026,12,23,21),null));
    expect(week.span(DateTime.utc(2026,12,23,10)).$1,DateTime.utc(2026,12,16,21));
    final range=AuditQuery(period:AuditPeriod.range,from:DateTime(2026,12),to:DateTime(2026,12,5));
    expect(range.span(DateTime.utc(2026,12,23)),(DateTime.utc(2026,11,30,21),DateTime.utc(2026,12,5,21)));
    expect(const AuditQuery().span(DateTime.utc(2026)),(null,null));
    expect(range.count,1);expect(range.copyWith(kinds:{0,4}).count,3);expect(range.cleared.narrowed,isFalse);
    expect(auditActionsNamed('إعتماد كابتن'),contains('captain.approve'));
    expect(auditActionsNamed('ا'),isEmpty);
  });
}
