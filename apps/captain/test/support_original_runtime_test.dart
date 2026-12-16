import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,session,jsonResponse,tapKey;
import 'captain_documents_original_runtime_test.dart' show photo;

/// Keeps tickets the way the server does, and can lose one reply.
class SupportServer {
  SupportServer(this.actor);
  final String actor;
  final sent=<http.Request>[];
  final tickets=<Ticket>[];
  bool loseReply=false;
  int uploads=0;
  static const staffId='77777777-7777-4777-8777-777777777777';
  static String id(int n)=>'${'$n'*8}-1111-4111-8111-111111111111';
  Ticket add(int n,String subject,{String status='open',List<TicketMessage>? messages,String category='trip'}){
    final t=Ticket(id:id(n),subject:subject,status:status,category:category,version:1,referenceNumber:'T-000$n',createdAt:DateTime.utc(2026,12,1),
      priority:category=='safety'?'urgent':'normal',messages:messages??[message(actor,'التفاصيل')]);
    tickets.add(t);return t;
  }
  int _messages=0;
  TicketMessage message(String sender,String body,[List<Attachment>? files])=>TicketMessage(id:'8888888${_messages++}-1111-4111-8111-111111111111',
    senderId:sender,body:body,createdAt:DateTime.utc(2026,12,1),attachments:files);
  http.Response? handle(http.Request r){
    if(r.url.host=='files.test')return http.Response('',200);
    final path=r.url.path.replaceFirst('/api/v1','');
    if(r.method!='GET')sent.add(r);
    if(path=='/attachments/uploads'){uploads++;return jsonResponse(UploadTicket(uploadId:id(9),uploadUrl:'https://files.test/put',method:'PUT',
      contentType:'image/png',expiresAt:DateTime.now().toUtc().add(const Duration(minutes:10)),requiredHeaders:const []).toJson());}
    if(path=='/attachments/uploads/${id(9)}/complete')return jsonResponse(UploadState(uploadId:id(9),status:'ready',attachmentId:id(9)).toJson());
    if(path=='/support/contact')return jsonResponse(const SupportContact(phone:'+9671000000').toJson());
    if(path=='/tickets'&&r.method=='GET')return jsonResponse(TicketPage(items:tickets).toJson());
    if(path=='/tickets'){
      final body=TicketInput.fromJson(jsonDecode(r.body) as Map<String,dynamic>);
      if(loseReply){loseReply=false;throw http.ClientException('lost');}
      final t=add(5,body.subject,category:body.category,messages:[message(actor,body.message,
        [for(final a in body.attachmentIds??const <String>[])Attachment(id:a,fileName:'document.png',contentType:'image/png',sizeBytes:1)])]);
      return jsonResponse(t.toJson());
    }
    for(final (i,t) in tickets.indexed){
      if(path=='/tickets/${t.id}')return jsonResponse(t.toJson());
      if(path=='/tickets/${t.id}/messages'){
        final m=message(actor,(jsonDecode(r.body) as Map)['body'] as String);
        tickets[i]=Ticket.fromJson(t.toJson()..['version']=t.version+1..['messages']=[...t.messages,m].map((x)=>x.toJson()).toList());
        return jsonResponse(m.toJson());
      }
    }
    return null;
  }
}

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

void main(){
  testWidgets('original 27, 35 and 46 report, follow and answer one ticket',(tester)async{
    final server=SupportServer(session().actorId);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'captain',enableSupport:true,documentImages:({required bool camera})async=>photo,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async=>server.handle(r)??http.Response('{}',404,headers:{'content-type':'application/json'})));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:deps));
    await until(tester,screen(53));
    await tapKey(tester,'captain-53-fig-32:2690');
    await until(tester,screen(15));
    await tapKey(tester,'captain-15-fig-19:2152');await until(tester,screen(17));
    await tapKey(tester,'captain-17-fig-19:2186');
    await until(tester,find.text('لا توجد تذاكر بعد'));
    await tapKey(tester,'captain-17-fig-19:2184');await until(tester,screen(27));
    await tapKey(tester,'support-category');
    await until(tester,find.text('مشكلة في الدفع'));
    await tester.tap(find.text('مشكلة في الدفع'));await tester.pumpAndSettle();
    await write(tester,'لم تصل التسوية');
    await tapKey(tester,'captain-27-fig-19:2198');
    await until(tester,screen(35));
    await until(tester,find.text('تذكرة T-0005'));
    expect(find.text('بانتظار رد الدعم'),findsOneWidget);expect(find.text('لا توجد مرفقات'),findsOneWidget);
    expect(find.text('تم استلام البلاغ'),findsNothing);
    await tapKey(tester,'captain-35-fig-32:2722');await until(tester,screen(46));
    await write(tester,'هل من جديد؟');
    await tapKey(tester,'captain-46-fig-32:2754');
    await until(tester,screen(35));
    expect(server.tickets.single.messages.last.body,'هل من جديد؟');
    await tapKey(tester,'support-conversation');
    await until(tester,find.widgetWithText(Card,'هل من جديد؟'));
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
