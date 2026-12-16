import 'dart:typed_data';
import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_rider/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,session,jsonResponse,tapKey;
import 'cancellation_receipt_original_runtime_test.dart' show CashFixture,tripId;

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

final photo=Uint8List.fromList(base64Decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=='));

void main(){
  Future<SupportServer> open(WidgetTester tester,List<String> dialled)async{
    final server=SupportServer(session().actorId);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'rider',enableSupport:true,documentImages:({required bool camera})async=>photo,
      dial:(phone)async{dialled.add(phone);return true;},documentScanInterval:const Duration(milliseconds:5),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        if(r.url.path=='/api/v1/me/places')return jsonResponse({'items':[]});
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(items:[CashFixture().trip('completed',5)]).toJson());
        return server.handle(r)??(throw StateError('Unexpected ${r.method} ${r.url.path}'));
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'rider',screens:nuqlaScreens,start:1,home:2,dependencies:deps));
    await until(tester,screen(2));
    await tapKey(tester,'rider-02-fig-19:1980');
    await tapKey(tester,'rider-31-fig-19:2000');
    await until(tester,screen(41));
    return server;
  }

  testWidgets('original 54 sends one real ticket with trip and photo after a lost reply',(tester)async{
    final server=await open(tester,[]);
    await tapKey(tester,'rider-41-fig-32:2600');await until(tester,screen(54));
    expect(find.text('NU-1048'),findsNothing);expect(find.text('مشكلة في رحلة'),findsOneWidget);
    await tapKey(tester,'rider-54-fig-32:2598');
    expect(server.sent,isEmpty);
    await write(tester,'نسيت حقيبتي\nلونها أسود');
    await tapKey(tester,'support-trip');
    await until(tester,find.textContaining('مكتملة'));
    await tester.tap(find.textContaining('مكتملة'));await tester.pumpAndSettle();
    await tapKey(tester,'support-image');
    await until(tester,find.byKey(const ValueKey('document-image-gallery')));
    await tester.tap(find.byKey(const ValueKey('document-image-gallery')));
    await until(tester,find.text('صورة جاهزة للإرسال'));
    server.loseReply=true;
    await tapKey(tester,'rider-54-fig-32:2598');
    await until(tester,find.textContaining('تعذّر الاتصال'));
    expect(screen(54),findsOneWidget);
    await tapKey(tester,'rider-54-fig-32:2598');
    await until(tester,screen(59));
    final writes=server.sent.where((r)=>r.url.path=='/api/v1/tickets').toList();
    expect(writes,hasLength(2));expect(server.uploads,1);
    expect(writes[0].headers['idempotency-key'],writes[1].headers['idempotency-key']);
    expect(jsonDecode(writes[1].body),{'subject':'مشكلة في رحلة','category':'trip','message':'نسيت حقيبتي\nلونها أسود',
      'tripId':tripId,'attachmentIds':[SupportServer.id(9)]});
    await until(tester,find.text('T-0005 • بانتظار الرد'));
    expect(find.text('T-1042'),findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 59 opens the conversation and sends an answer',(tester)async{
    final server=await open(tester,[]);
    server.add(1,'الأولى',status:'inProgress',messages:[server.message(server.actor,'أين حقيبتي؟'),server.message(SupportServer.staffId,'وجدناها')]);
    server.add(2,'الثانية');server.add(3,'الثالثة',status:'closed');
    await tapKey(tester,'rider-41-fig-32:2606');
    await until(tester,find.text('T-0001 • قيد المعالجة'));
    expect(find.text('الثالثة'),findsNothing);
    await tester.fling(screen(59),const Offset(0,-200),1000);
    await until(tester,find.text('T-0003 • مغلقة'));
    await tester.fling(screen(59),const Offset(0,200),1000);
    await until(tester,find.text('الأولى'));
    await tapKey(tester,'support-row-0');
    await until(tester,find.text('وجدناها'));
    await tester.enterText(find.byKey(const ValueKey('ticket-reply')),'شكرًا لكم');
    await tester.tap(find.byKey(const ValueKey('ticket-send')));
    await until(tester,find.widgetWithText(Card,'شكرًا لكم'));
    expect(server.sent.single.url.path,endsWith('/messages'));
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('an emergency offers the call first, then an urgent ticket',(tester)async{
    final dialled=<String>[];final server=await open(tester,dialled);
    await tapKey(tester,'rider-41-fig-32:2602');
    await until(tester,find.text('+9671000000'));
    await tester.tap(find.byKey(const ValueKey('support-call')));
    await until(tester,screen(54));
    expect(dialled,['+9671000000']);
    await write(tester,'أحتاج المساعدة');
    await tapKey(tester,'rider-54-fig-32:2598');
    await until(tester,find.text('T-0005 • عاجلة'));
    expect((jsonDecode(server.sent.single.body) as Map)['category'],'safety');
    await tester.pumpWidget(const SizedBox());
  });
}
