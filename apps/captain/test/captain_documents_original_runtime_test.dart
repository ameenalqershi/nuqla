import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,session,jsonResponse,tapKey;

const idDoc='11111111-1111-4111-8111-111111111111',licenseDoc='22222222-2222-4222-8222-222222222222';
const uploadId='33333333-3333-4333-8333-333333333333',newDoc='44444444-4444-4444-8444-444444444444';
final photo=base64Decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==');

void main(){
  late List<http.Request> sent;
  late List<Document> stored;
  late String scan;
  var loseSubmitReply=false;
  /// With [joining] the captain is not approved yet, and only the license is missing.
  Future<AppDependencies> open(WidgetTester tester,{bool joining=false})async{
    sent=[];scan='ready';loseSubmitReply=false;
    stored=[Document(id:idDoc,kind:'id',status:'pending',expiresAt:DateTime.utc(2028,3,4)),
      const Document(id:licenseDoc,kind:'license',status:'rejected',rejectionReason:'unclear',
        reuploadInstructions:'أرفق الوجهين')];
    if(joining)stored.add(const Document(id:'99999999-9999-4999-8999-999999999991',kind:'vehicle',status:'pending'));
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'captain',enableCaptainDocuments:true,enableCaptainRegistration:joining,
      documentKindLabels:const {'id':'الهوية الشخصية','license':'رخصة القيادة','vehicle':'استمارة المركبة'},
      vehicleDocumentKinds:const {'vehicle'},documentRejectionReasons:const {'unclear':'الصورة غير واضحة'},
      documentImages:({required bool camera})async=>photo,documentScanInterval:const Duration(milliseconds:5),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        sent.add(r);
        if(r.url.host=='files.test'){
          expect(r.method,'PUT');expect(r.headers.containsKey('authorization'),isFalse);
          expect(r.headers['x-amz-checksum-sha256'],'sum');expect(r.bodyBytes,photo);
          return http.Response('',200);
        }
        expect(r.headers['authorization'],'Bearer access-token-verified');
        switch(joining?r.url.path:''){
          case '/api/v1/captains/me':return jsonResponse(Captain(id:session().actorId,fullName:'كابتن جديد',
            phone:'+967777123456',status:'pending',availability:'offline',version:3,
            vehicle:Vehicle(id:newDoc,captainId:session().actorId,categoryId:idDoc,make:'Toyota',model:'Yaris',
              plate:'1-99881',color:'أبيض',seats:4,status:'pending',version:1,manufactureYear:2018)).toJson());
          case '/api/v1/cities':return jsonResponse(const CityPage(items:[]).toJson());
          case '/api/v1/vehicle-categories':return jsonResponse(const VehicleCategoryPage(items:[]).toJson());
        }
        final path=r.url.path.replaceFirst('/api/v1/captains/me/documents','');
        if(r.method=='GET'&&path.isEmpty)return jsonResponse(DocumentPage(items:stored).toJson());
        if(path=='/upload')return jsonResponse(UploadTicket(uploadId:uploadId,uploadUrl:'https://files.test/put?sig=1',
          expiresAt:DateTime.now().toUtc().add(const Duration(minutes:10)),method:'PUT',contentType:'image/png',
          requiredHeaders:const [UploadHeader(name:'Content-Type',value:'image/png'),
            UploadHeader(name:'x-amz-checksum-sha256',value:'sum')]).toJson());
        if(path=='/uploads/$uploadId/complete')return jsonResponse(const UploadState(uploadId:uploadId,status:'verifying').toJson());
        if(path=='/uploads/$uploadId')return jsonResponse(UploadState(uploadId:uploadId,status:scan,
          attachmentId:scan=='ready'?uploadId:null).toJson());
        if(r.method=='POST'&&path.isEmpty){
          final body=DocumentInput.fromJson(jsonDecode(r.body) as Map<String,dynamic>);
          final result=Document(id:newDoc,kind:body.kind,status:'pending',expiresAt:body.expiresAt,version:1,
            file:Attachment(id:body.uploadId,fileName:'document.png',contentType:'image/png',sizeBytes:photo.length));
          stored=[for(final d in stored)if(d.kind!=body.kind)d,result];
          if(loseSubmitReply){loseSubmitReply=false;throw http.ClientException('lost');}
          return jsonResponse(result.toJson());
        }
        throw StateError('Unexpected ${r.method} ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:joining?53:15,dependencies:deps));
    if(joining){
      await settle(tester,find.byKey(const ValueKey('screen-53')));
      await tapKey(tester,'captain-53-fig-32:2690');
    }
    await settle(tester,find.byKey(const ValueKey('screen-15')));
    await tapKey(tester,'captain-15-fig-19:2148');
    await settle(tester,find.text('مرفوضة'));
    return deps;
  }
  Future<void> fill(WidgetTester tester)async{
    await tapKey(tester,'captain-34-expiry');
    await tester.tap(find.text('OK').evaluate().isEmpty?find.text('حسنًا'):find.text('OK'));
    await tester.pumpAndSettle();
    await tapKey(tester,'captain-34-image');
    await tester.tap(find.byKey(const ValueKey('document-image-gallery')));
    await settle(tester,find.text('تم اختيار الصورة'));
  }

  testWidgets('original 16, 37 and 34 show real states and submit a replacement once',(tester)async{
    await open(tester);
    expect(find.byKey(const ValueKey('screen-16')),findsOneWidget);
    expect(find.text('قيد المراجعة • حتى 2028/03/04'),findsOneWidget);
    expect(find.text('لم تُرفع بعد'),findsOneWidget);
    for(final sample in ['التأمين','تم التحقق','سارية','تنتهي قريباً'])expect(find.text(sample),findsNothing);
    await tapKey(tester,'captain-16-fig-19:2176');
    expect(find.byKey(const ValueKey('screen-36')),findsOneWidget);
    await tapKey(tester,'captain-36-fig-32:2724');
    expect(find.byKey(const ValueKey('screen-16')),findsOneWidget);
    await tapKey(tester,'captain-16-fig-19:2178');
    expect(find.text('الصورة غير واضحة. أرفق الوجهين'),findsOneWidget);
    await tapKey(tester,'captain-37-fig-32:2728');
    expect(find.byKey(const ValueKey('screen-34')),findsOneWidget);
    expect(find.text('رخصة القيادة'),findsOneWidget);
    final before=sent.length;
    await tapKey(tester,'captain-34-fig-19:2200');
    expect(find.text('اختر تاريخ الانتهاء وأرفق صورة الوثيقة'),findsOneWidget);
    expect(sent.length,before);
    // With the photo chosen, only the date is asked for.
    await tapKey(tester,'captain-34-image');
    await tester.tap(find.byKey(const ValueKey('document-image-gallery')));
    await settle(tester,find.text('تم اختيار الصورة'));
    await tapKey(tester,'captain-34-fig-19:2200');
    expect(find.text('اختر تاريخ انتهاء الوثيقة'),findsOneWidget);
    expect(sent.length,before);
    await fill(tester);
    loseSubmitReply=true;
    await tapKey(tester,'captain-34-fig-19:2200');
    await settle(tester,find.textContaining('تعذّر الاتصال'));
    expect(find.byKey(const ValueKey('screen-34')),findsOneWidget);
    await tapKey(tester,'captain-34-fig-19:2200');
    await settle(tester,find.byKey(const ValueKey('screen-16')));
    final submits=sent.where((r)=>r.method=='POST'&&r.url.path.endsWith('/documents')).toList();
    expect(submits,hasLength(2));
    expect(submits[0].headers['idempotency-key'],submits[1].headers['idempotency-key']);
    expect(submits[0].body,submits[1].body);
    expect(sent.where((r)=>r.url.host=='files.test'),hasLength(1));
    final upload=jsonDecode(sent.firstWhere((r)=>r.url.path.endsWith('/upload')).body) as Map<String,dynamic>;
    expect(upload['purpose'],'identity');expect(upload['contentType'],'image/png');
    expect(find.text('مرفوضة'),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('the last paper of a new captain opens original 36',(tester)async{
    await open(tester,joining:true);
    await tapKey(tester,'captain-16-fig-19:2178');
    await tapKey(tester,'captain-37-fig-32:2728');
    await fill(tester);
    await tapKey(tester,'captain-34-fig-19:2200');
    await settle(tester,find.byKey(const ValueKey('screen-36')));
    await tapKey(tester,'captain-36-fig-32:2724');
    expect(find.byKey(const ValueKey('screen-16')),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a vehicle photo refused by the scan is never submitted',(tester)async{
    await open(tester);
    scan='rejected';
    await tapKey(tester,'captain-16-fig-19:2180');
    expect(find.byKey(const ValueKey('screen-34')),findsOneWidget);
    await fill(tester);
    await tapKey(tester,'captain-34-fig-19:2200');
    await settle(tester,find.text('لم يُقبل الملف بعد فحصه، اختر صورة أخرى'));
    expect(find.text('إرفاق ملف واضح'),findsOneWidget);
    expect((jsonDecode(sent.firstWhere((r)=>r.url.path.endsWith('/upload')).body) as Map)['purpose'],'vehicleDocument');
    expect(sent.where((r)=>r.method=='POST'&&r.url.path.endsWith('/documents')),isEmpty);
    await tester.pumpWidget(const SizedBox());
  });

  test('the feature refuses an incomplete configuration',(){
    expect(()=>AppDependencies(role:'captain',enableCaptainDocuments:true,baseUri:Uri.parse('https://api.test'),
      vault:MemoryVault()),throwsArgumentError);
  });
}
Future<void> settle(WidgetTester tester,Finder finder)async{
  for(var i=0;i<100&&finder.evaluate().isEmpty;i++){
    await tester.runAsync(()=>Future<void>.delayed(const Duration(milliseconds:20)));
    await tester.pump(const Duration(milliseconds:20));
  }
  await tester.pumpAndSettle();expect(finder,findsOneWidget);
}
