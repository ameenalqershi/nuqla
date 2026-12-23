import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'control_captains_original_runtime_test.dart' show captain,id;
import 'control_trip_original_runtime_test.dart' show controlSession,ready;
import 'original_runtime_test.dart' show MemoryVault,jsonResponse,tapKey;

const grants=['cap-01.listCaptains','cap-01.listCaptainDocuments','cap-01.getCaptainById',
  'cap-01.reviewDocument','cap-01.reviewCaptain','eng-02.getAttachmentAccess'];
final photo=base64Decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==');
Document document(int n,String kind,{String status='pending',int version=1})=>Document(id:id(n),kind:kind,status:status,
  version:version,expiresAt:DateTime.utc(2028,3,4),
  file:Attachment(id:id(n+4),fileName:'document.png',contentType:'image/png',sizeBytes:photo.length));

void main(){
  late List<http.Request> writes;
  late List<Document> rows;
  late int opens;
  var loseReply=false,paged=false,offline=false,captainStatus='pending';
  Vehicle? vehicle;
  Future<void> open(WidgetTester tester,{List<String> session=grants,Vehicle? registered,List<String> kinds=const ['id','license']})async{
    writes=[];opens=0;loseReply=false;vehicle=registered;
    rows=[document(1,kinds[0]),document(2,kinds[1])];
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'control',enableControlCaptains:true,enableDocumentReview:true,
      documentKindLabels:const {'id':'الهوية الشخصية','license':'رخصة القيادة'},
      documentRejectionReasons:const {'unclear':'الصورة غير واضحة'},
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=controlSession(session),
      transport:MockClient((r)async{
        if(r.url.host=='files.test'){
          if(offline)throw http.ClientException('offline');
          expect(r.headers.containsKey('authorization'),isFalse);
          return http.Response.bytes(photo,200);
        }
        final path=r.url.path;
        if(r.method=='GET'){
          if(path=='/api/v1/captains')return jsonResponse(CaptainPage(items:[captain(1,status:'pending',availability:'offline')]).toJson());
          if(path.endsWith('/documents')){
            // The server sends a page at a time, and says when there is another.
            final second=r.url.queryParameters['cursor']!=null;
            return jsonResponse(paged?DocumentPage(items:[rows[second?1:0]],nextCursor:second?null:'a'*32).toJson()
                :DocumentPage(items:rows).toJson());
          }
          if(path.startsWith('/api/v1/attachments/')){opens++;return jsonResponse(AttachmentAccess(url:'https://files.test/read?sig=1',
            expiresAt:DateTime.now().toUtc().add(const Duration(minutes:2))).toJson());}
          if(path=='/api/v1/captains/${id(1)}'){
            final row=captain(1,status:captainStatus,availability:'offline').toJson();
            if(vehicle!=null)row['vehicle']=vehicle!.toJson();
            return jsonResponse({'captain':row});
          }
        }
        writes.add(r);
        final body=jsonDecode(r.body) as Map<String,dynamic>;
        if(path.startsWith('/api/v1/documents/')){
          final index=rows.indexWhere((d)=>path.contains(d.id)),d=rows[index];
          if(loseReply){loseReply=false;throw http.ClientException('lost');}
          expect(r.headers['if-match'],'"${d.version}"');
          final status=body['decision']=='approve'?'approved':'rejected';
          rows[index]=document(index+1,d.kind,status:status,version:d.version!+1);
          return jsonResponse(rows[index].toJson());
        }
        if(path.startsWith('/api/v1/vehicles/')){
          expect(r.headers['if-match'],'"2"');
          vehicle=Vehicle.fromJson({...vehicle!.toJson(),'status':'approved','version':3});
          return jsonResponse(vehicle!.toJson());
        }
        expect(path,'/api/v1/captains/${id(1)}/decision');
        return jsonResponse(captain(1,availability:'offline').toJson());
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:26,dependencies:deps));
    await ready(tester,find.byKey(const ValueKey('screen-26')));
    await tapKey(tester,'control-26-fig-19:2368');
    await tapKey(tester,'control-06-fig-32:2822');
    await ready(tester,find.text('كابتن رقم 1'));
    await tapKey(tester,'control-68-fig-32:2948');
    await ready(tester,find.text('الهوية الشخصية'));
  }
  Future<void> view(WidgetTester tester,int index)async{
    // The viewer turns a wheel until the file is there, so nothing settles before it.
    await tester.tap(find.byKey(ValueKey('control-08-document-$index')));
    await ready(tester,find.byKey(const ValueKey('document-file-viewer')));
    await tester.tap(find.text('إغلاق'));await tester.pumpAndSettle();
  }

  testWidgets('original 08 approves only after every file was opened, then the captain',(tester)async{
    await open(tester);
    await tapKey(tester,'control-08-fig-32:2828');
    await ready(tester,find.text('افتح ملف كل وثيقة قبل الاعتماد'));
    await view(tester,0);
    expect(writes,isEmpty);
    expect(find.text('اضغط الوثيقة لعرض ملفها'),findsOneWidget);
    await view(tester,1);
    expect(opens,2);
    expect(find.text('فُتحت ملفات هذه الصفحة'),findsOneWidget);
    await tapKey(tester,'control-08-fig-32:2828');
    await ready(tester,find.byKey(const ValueKey('screen-49')));
    expect(writes.map((r)=>r.url.path),['/api/v1/documents/${id(1)}/decision','/api/v1/documents/${id(2)}/decision',
      '/api/v1/captains/${id(1)}/decision']);
    expect(writes.last.headers['if-match'],'"3"');
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('each document button is named after the document it opens',(tester)async{
    final semantics=tester.ensureSemantics();
    // The design draws «رخصة القيادة» on the second row; here it is the first.
    await open(tester,kinds:const ['license','id']);
    String name(int row)=>tester.getSemantics(find.byKey(ValueKey('control-08-document-$row'))).label;
    expect(name(0),contains('رخصة القيادة'));
    expect(name(1),contains('الهوية الشخصية'));
    semantics.dispose();
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 08 says when more documents wait on the next page',(tester)async{
    paged=true;addTearDown(()=>paged=false);
    await open(tester);
    expect(find.text('اضغط الوثيقة لعرض ملفها'),findsOneWidget);
    await view(tester,0);
    expect(find.text('اسحب لأعلى لبقية الوثائق'),findsOneWidget);
    await tester.fling(find.byKey(const ValueKey('screen-8')),const Offset(0,-250),1500);
    await ready(tester,find.text('رخصة القيادة'));
    expect(find.text('اسحب لأعلى لبقية الوثائق'),findsNothing);
    await view(tester,0);
    expect(find.text('فُتحت ملفات هذه الصفحة'),findsOneWidget);
    expect(writes,isEmpty);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('approving a captain whose documents were all approved before says so and writes nothing',(tester)async{
    captainStatus='approved';addTearDown(()=>captainStatus='pending');
    await open(tester);
    rows=[document(1,'id',status:'approved'),document(2,'license',status:'approved')];
    await tapKey(tester,'control-08-fig-32:2828');
    await ready(tester,find.text('الكابتن ووثائقه معتمدة من قبل، ولا شيء ينتظر الاعتماد'));
    expect(find.byKey(const ValueKey('screen-49')),findsNothing);
    expect(writes,isEmpty);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a suspended captain keeps the suspension: documents are approved, the account is not asked for',(tester)async{
    captainStatus='suspended';addTearDown(()=>captainStatus='pending');
    await open(tester);
    await view(tester,0);await view(tester,1);
    await tapKey(tester,'control-08-fig-32:2828');
    await ready(tester,find.text('اعتُمدت الوثائق، والحساب موقوف فيُعاد تفعيله من «إدارة الحساب»'));
    expect(writes.map((r)=>r.url.path),['/api/v1/documents/${id(1)}/decision','/api/v1/documents/${id(2)}/decision']);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('approval covers the pending vehicle so the captain can work',(tester)async{
    final car=Vehicle(id:id(9),captainId:id(1),categoryId:id(8),make:'Toyota',model:'Corolla',plate:'1',color:'White',
      seats:4,status:'pending',version:2,manufactureYear:2022);
    await open(tester,registered:car);
    await view(tester,0);await view(tester,1);
    await tapKey(tester,'control-08-fig-32:2828');
    await ready(tester,find.text('اعتماد المركبة خارج صلاحياتك'));
    expect(writes.where((r)=>r.url.path.contains('/captains/')),isEmpty);
    await tester.pumpWidget(const SizedBox());
    await open(tester,session:[...grants,'cap-02.reviewVehicle'],registered:car);
    await view(tester,0);await view(tester,1);
    await tapKey(tester,'control-08-fig-32:2828');
    await ready(tester,find.byKey(const ValueKey('screen-49')));
    expect(writes.skip(2).map((r)=>r.url.path),['/api/v1/vehicles/${id(9)}/decision','/api/v1/captains/${id(1)}/decision']);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 57 rejects the opened document with a reason and an exact retry',(tester)async{
    await open(tester);
    await tapKey(tester,'control-08-fig-32:2826');
    expect(find.byKey(const ValueKey('screen-8')),findsOneWidget);
    await view(tester,1);
    await tapKey(tester,'control-08-fig-32:2826');
    await ready(tester,find.byKey(const ValueKey('screen-57')));
    expect(find.text('كابتن رقم 1'),findsOneWidget);expect(find.text('رخصة القيادة'),findsOneWidget);
    expect(find.text('C-1042'),findsNothing);
    await tapKey(tester,'control-57-fig-32:2918');
    expect(writes,isEmpty);
    await tester.tap(find.byKey(const ValueKey('design-field-document-reason')));await tester.pumpAndSettle();
    await tester.tap(find.text('الصورة غير واضحة').last);await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const ValueKey('design-field-control-document-instructions')),'أرفق الوجهين');
    loseReply=true;
    await tapKey(tester,'control-57-fig-32:2918');
    await ready(tester,find.textContaining('تعذّر الاتصال'));
    await tapKey(tester,'control-57-fig-32:2918');
    await ready(tester,find.byKey(const ValueKey('screen-49')));
    expect(writes,hasLength(2));
    expect(writes[0].headers['idempotency-key'],writes[1].headers['idempotency-key']);
    expect(jsonDecode(writes[1].body),{'decision':'reject','reasonCode':'unclear','reuploadInstructions':'أرفق الوجهين'});
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('the photo check walks through every file, beside what the account says',(tester)async{
    await open(tester);
    await tester.tap(find.byKey(const ValueKey('control-08-document-all')));
    await ready(tester,find.byKey(const ValueKey('document-file-viewer')));
    expect(find.text('1 من 2'),findsOneWidget);
    expect(find.text('كابتن رقم 1'),findsOneWidget);
    await tester.tap(find.text('التالية'));
    await tester.pump();
    await ready(tester,find.byKey(const ValueKey('document-file-viewer')));
    expect(find.text('2 من 2'),findsOneWidget);
    await tester.tap(find.text('إغلاق'));await tester.pumpAndSettle();
    expect(opens,2);
    // Both files were opened there, so the decision is allowed.
    await tapKey(tester,'control-08-fig-32:2828');
    await ready(tester,find.byKey(const ValueKey('screen-49')));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a file that does not open says so and can be asked for again',(tester)async{
    await open(tester);
    offline=true;addTearDown(()=>offline=false);
    await tester.tap(find.byKey(const ValueKey('control-08-document-0')));
    await ready(tester,find.text('إعادة المحاولة'));
    expect(find.byKey(const ValueKey('document-file-viewer')),findsNothing);
    offline=false;
    await tester.tap(find.text('إعادة المحاولة'));
    await ready(tester,find.byKey(const ValueKey('document-file-viewer')));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('without file access there is no viewer and no decision',(tester)async{
    await open(tester,session:grants.take(2).toList());
    for(final press in const ['control-08-document-0','control-08-document-all']){
      await tapKey(tester,press);
      await ready(tester,find.textContaining('عرض ملفات الوثائق خارج صلاحياتك'));
      tester.state<NavigatorState>(find.byType(Navigator).last).pop();await tester.pumpAndSettle();
    }
    await tapKey(tester,'control-08-fig-32:2828');
    await ready(tester,find.textContaining('اعتماد الوثائق خارج صلاحياتك'));
    expect(opens,0);expect(writes,isEmpty);
    await tester.pumpWidget(const SizedBox());
  });
}
