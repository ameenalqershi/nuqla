import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,jsonResponse,tapKey;
import 'control_trip_original_runtime_test.dart' show controlSession;

Future<void> until(WidgetTester tester,Finder finder)async{
  for(var i=0;i<100&&finder.evaluate().isEmpty;i++){
    await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:10)));
    await tester.pump(const Duration(milliseconds:20));
  }
  await tester.pumpAndSettle();expect(finder,findsOneWidget);
}
Finder screen(int n)=>find.byKey(ValueKey('screen-$n'));
Future<void> write(WidgetTester tester,String text)async{
  await tapKey(tester,'support-message');
  await until(tester,find.byKey(const ValueKey('support-message-text')));
  await tester.enterText(find.byKey(const ValueKey('support-message-text')),text);
  await tester.tap(find.byKey(const ValueKey('support-message-save')));await tester.pumpAndSettle();
}

String id(int n)=>'${'$n'*8}-1111-4111-8111-111111111111';
const operations=['eng-02.listTickets','eng-02.getTicket','eng-02.updateTicket','eng-02.addTicketMessage','eng-02.closeTicket','eng-02.getSupportSummary'];
Ticket ticket(int n,{String status='open',String priority='normal',int version=1,String? staff,List<TicketMessage>? messages})=>Ticket(id:id(n),subject:'موضوع $n',
  status:status,category:'trip',version:version,referenceNumber:'T-000$n',createdAt:DateTime.utc(2026,12,1),priority:priority,requesterDisplayName:'عميل $n',
  assignedStaffId:staff,assignedStaffName:staff==null?null:'هدى',messages:messages??[TicketMessage(id:id(8),senderId:id(7),body:'رسالة $n',createdAt:DateTime.utc(2026,12,1))]);

void main(){
  testWidgets('original 19, 41 and 64 take, answer and close a real ticket',(tester)async{
    final sent=<http.Request>[];final lists=<String>[];
    var first=ticket(1,priority:'urgent');
    final session=controlSession(operations);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'control',enableSupport:true,baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session,
      transport:MockClient((r)async{
        final path=r.url.path.replaceFirst('/api/v1','');
        if(path=='/tickets/summary')return jsonResponse(SupportSummary(closedThisWeek:6+sent.length).toJson());
        if(path=='/tickets'){
          lists.add(r.url.query);
          return jsonResponse(TicketPage(items:r.url.queryParameters['status']=='closed'?[ticket(5,status:'closed')]:[first,ticket(2),ticket(3),ticket(4)]).toJson());
        }
        if(r.method=='PUT'){
          sent.add(r);
          final u=TicketUpdate.fromJson(jsonDecode(r.body) as Map<String,dynamic>);
          // The server refuses to hand a ticket to someone while it closes.
          expect(u.status=='closed'&&u.assignedStaffId!=first.assignedStaffId,isFalse);
          first=ticket(1,status:u.status,priority:'urgent',version:2,staff:u.assignedStaffId,messages:[...first.messages,
            TicketMessage(id:id(9),senderId:session.actorId,body:u.message!,createdAt:DateTime.utc(2026,12,1))]);
        }
        if(path=='/tickets/${id(1)}')return jsonResponse(first.toJson());
        throw StateError('Unexpected ${r.method} $path');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:26,dependencies:deps));
    await until(tester,screen(26));
    await tapKey(tester,'control-26-local-11-19-125-83');await until(tester,screen(19));
    await until(tester,find.text('T-0001 • عاجلة'));
    await until(tester,find.text('أغلقت 6 هذا الأسبوع'));
    expect(find.text('موضوع 1 • عميل 1'),findsOneWidget);expect(find.text('#T-2041 • عاجلة'),findsNothing);
    await tester.fling(screen(19),const Offset(0,-200),1000);
    await until(tester,find.text('موضوع 4 • عميل 4'));
    await tapKey(tester,'control-19-fig-19:2324');
    await until(tester,find.text('T-0005 • مغلقة'));
    expect(lists.last,contains('status=closed'));
    // The closed list has one ticket, so the second row answers instead of staying silent.
    await tapKey(tester,'control-19-fig-19:2320');
    await until(tester,find.text('لا توجد تذكرة أخرى في هذه القائمة'));
    await tapKey(tester,'control-19-fig-19:2324');
    await until(tester,find.text('T-0001 • عاجلة'));
    await tapKey(tester,'control-19-fig-19:2318');await until(tester,screen(41));
    for(final text in ['عميل 1','موضوع 1','رسالة 1','لم تُسند بعد','غير مرتبطة برحلة'])expect(find.text(text),findsOneWidget);
    await tapKey(tester,'control-41-fig-32:2966');await until(tester,screen(64));
    expect(find.text('قيد المعالجة'),findsOneWidget);expect(find.text('أنا'),findsOneWidget);
    await tapKey(tester,'support-status');
    await until(tester,find.text('إغلاق التذكرة'));
    await tester.tap(find.text('إغلاق التذكرة'));await tester.pumpAndSettle();
    await until(tester,find.text('بلا مسؤول'));
    await tapKey(tester,'control-64-fig-32:2932');
    expect(sent,isEmpty);
    await write(tester,'تم الحل');
    await tapKey(tester,'control-64-fig-32:2932');
    await until(tester,screen(41));
    await until(tester,find.text('مغلقة'));
    expect(find.text('أُرسل ردك إلى العميل'),findsOneWidget);
    expect(find.text('تم الحل'),findsOneWidget);expect(find.text('لم تُسند بعد'),findsOneWidget);
    expect(sent.single.headers['if-match'],'"1"');
    expect(jsonDecode(sent.single.body),{'status':'closed','message':'تم الحل'});
    Navigator.of(tester.element(screen(41))).pop();
    await until(tester,find.text('أغلقت 7 هذا الأسبوع'));
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('saving a ticket that would stay the same sends nothing and says so',(tester)async{
    final sent=<http.Request>[];
    final session=controlSession(operations);
    final mine=ticket(1,status:'inProgress',staff:session.actorId);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'control',enableSupport:true,baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session,
      transport:MockClient((r)async{
        final path=r.url.path.replaceFirst('/api/v1','');
        if(r.method=='PUT')sent.add(r);
        if(path=='/tickets/summary')return jsonResponse(SupportSummary(closedThisWeek:0).toJson());
        if(path=='/tickets')return jsonResponse(TicketPage(items:[mine]).toJson());
        return jsonResponse(mine.toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:26,dependencies:deps));
    await until(tester,screen(26));
    await tapKey(tester,'control-26-local-11-19-125-83');await until(tester,screen(19));
    await until(tester,find.textContaining('T-0001'));
    await tapKey(tester,'control-19-fig-19:2318');await until(tester,screen(41));
    await tapKey(tester,'control-41-fig-32:2966');await until(tester,screen(64));
    await tapKey(tester,'control-64-fig-32:2932');
    await until(tester,find.text('لا جديد لحفظه. غيّر الحالة أو المسؤول، أو اكتب ردًا'));
    expect(screen(64),findsOneWidget);
    expect(sent,isEmpty);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('without the ticket list a press on the closed tickets says why',(tester)async{
    final asked=<String>[];
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'control',enableSupport:true,baseUri:Uri.parse('https://api.test'),
      vault:MemoryVault()..value=controlSession(const ['eng-02.getSupportSummary']),
      transport:MockClient((r)async{
        asked.add(r.url.path);
        return jsonResponse(SupportSummary(closedThisWeek:2).toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:26,dependencies:deps));
    await until(tester,screen(26));
    await tapKey(tester,'control-26-local-11-19-125-83');await until(tester,screen(19));
    await until(tester,find.text('التذاكر غير متاحة'));
    await tapKey(tester,'control-19-fig-19:2324');
    await until(tester,find.textContaining('تذاكر الدعم خارج صلاحياتك'));
    expect(asked.where((p)=>p.endsWith('/tickets')),isEmpty);
    await tester.pumpWidget(const SizedBox());
  });
}
