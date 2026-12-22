import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart';
import 'captain_documents_original_runtime_test.dart' show photo,settle;
import 'original_runtime_test.dart' show MemoryVault,session,jsonResponse,tapKey;

const cityId='11111111-1111-4111-8111-111111111111',categoryId='22222222-2222-4222-8222-222222222222';
const vehicleId='33333333-3333-4333-8333-333333333333';
String upload(int n)=>'4444444$n-4444-4444-8444-444444444444';

Finder editable(String key)=>find.byWidgetPredicate((w)=>w is TextField&&w.enabled==true&&w.key==ValueKey('design-field-$key'));

void main(){
  testWidgets('joining before sign-in explains the phone step',(tester)async{
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'captain',enableCaptainDocuments:true,enableCaptainRegistration:true,
      documentKindLabels:const {'id':'الهوية'},documentRejectionReasons:const {'unclear':'غير واضحة'},
      documentImages:({required bool camera})async=>photo,baseUri:Uri.parse('https://api.test'),vault:MemoryVault(),
      transport:MockClient((r)async=>throw StateError('No request expected')));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:deps));
    await settle(tester,find.byKey(const ValueKey('screen-44')));
    await tapKey(tester,'captain-44-local-2-23-20-330');
    expect(find.textContaining('وسنكمل تسجيلك بعدها'),findsOneWidget);
    expect(find.byKey(const ValueKey('screen-23')),findsNothing);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a new captain completes original 23, 24 and 25 with real data',(tester)async{
    final sent=<http.Request>[];
    final actor=session().actorId;
    var name='',version=1,uploads=0,loseVehicleReply=true;
    Vehicle? vehicle;
    Captain captain()=>Captain(id:actor,fullName:name,phone:'+967777123456',status:'pending',availability:'offline',
      version:version,vehicle:vehicle);
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'captain',enableCaptainDocuments:true,enableCaptainRegistration:true,
      documentKindLabels:const {'id':'الهوية الشخصية','license':'رخصة القيادة','vehicle':'استمارة المركبة'},
      vehicleDocumentKinds:const {'vehicle'},documentRejectionReasons:const {'unclear':'الصورة غير واضحة'},
      documentImages:({required bool camera})async=>photo,documentScanInterval:const Duration(milliseconds:5),
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=session(),
      transport:MockClient((r)async{
        if(r.url.host=='files.test')return http.Response('',200);
        final path=r.url.path.replaceFirst('/api/v1','');
        if(r.method!='GET')sent.add(r);
        Map<String,dynamic> body()=>jsonDecode(r.body) as Map<String,dynamic>;
        switch('${r.method} $path'){
          case 'GET /captains/me':return jsonResponse(captain().toJson());
          case 'GET /captains/me/documents':return jsonResponse(const DocumentPage(items:[]).toJson());
          case 'GET /cities':return jsonResponse(const CityPage(items:[City(id:cityId,name:'عدن',enabled:true)]).toJson());
          case 'GET /vehicle-categories':return jsonResponse(const VehicleCategoryPage(items:[
            VehicleCategory(id:categoryId,name:'اقتصادي',seats:4,enabled:true,version:1)]).toJson());
          case 'POST /captains/me/registration':
            name=body()['fullName'] as String;version++;return jsonResponse(captain().toJson());
          case 'POST /captains/me/documents/upload':
            final id=upload(++uploads);
            return jsonResponse(UploadTicket(uploadId:id,uploadUrl:'https://files.test/put',method:'PUT',contentType:'image/png',
              expiresAt:DateTime.now().toUtc().add(const Duration(minutes:10)),
              requiredHeaders:const [UploadHeader(name:'Content-Type',value:'image/png')]).toJson());
          case 'POST /captains/me/identity':version++;return jsonResponse(captain().toJson());
          case 'PUT /captains/me/vehicle':
            final v=VehicleInput.fromJson(body());version++;
            vehicle=Vehicle(id:vehicleId,captainId:actor,categoryId:v.categoryId,make:v.make,model:v.model,plate:v.plate,
              color:v.color,seats:v.seats,status:'pending',version:2,manufactureYear:v.manufactureYear);
            if(loseVehicleReply){loseVehicleReply=false;throw http.ClientException('lost');}
            return jsonResponse(vehicle!.toJson());
        }
        if(path.endsWith('/complete'))return jsonResponse(UploadState(uploadId:upload(uploads),attachmentId:upload(uploads),status:'ready').toJson());
        throw StateError('Unexpected ${r.method} $path');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'captain',screens:nuqlaScreens,start:44,home:53,dependencies:deps));
    await settle(tester,find.byKey(const ValueKey('screen-23')));
    await settle(tester,editable('captain-join-name'));
    expect(find.text('صنعاء'),findsNothing);expect(find.text('+967777123456'),findsOneWidget);
    await tapKey(tester,'captain-23-fig-19:2190');
    expect(find.text('اكتب اسمك الكامل كما في الهوية'),findsOneWidget);expect(sent,isEmpty);
    await tester.enterText(find.byKey(const ValueKey('design-field-captain-join-name')),'كابتن جديد');
    await tapKey(tester,'captain-23-fig-19:2190');
    await settle(tester,find.byKey(const ValueKey('screen-24')));
    await settle(tester,editable('captain-join-number'));
    await tester.enterText(find.byKey(const ValueKey('design-field-captain-join-number')),'01234567890');
    for(final (index,key) in ['captain-24-identity','captain-24-license'].indexed){
      await tapKey(tester,key);
      await tester.tap(find.byKey(const ValueKey('document-image-gallery')));
      await settle(tester,find.byType(DatePickerDialog));await tester.pumpAndSettle();
      await tester.tap(find.text('OK').evaluate().isEmpty?find.text('حسنًا'):find.text('OK'));
      await tester.pumpAndSettle();
      await settle(tester,find.byWidgetPredicate((w)=>find.textContaining('تم الاختيار').evaluate().length==index+1&&w is MaterialApp));
    }
    expect(find.textContaining('تم الاختيار'),findsNWidgets(2));
    await tapKey(tester,'captain-24-fig-19:2192');
    await settle(tester,find.byKey(const ValueKey('screen-25')));
    final identity=jsonDecode(sent.last.body) as Map<String,dynamic>;
    expect([identity['nationalNumber'],identity['identityUploadId'],identity['drivingLicenseUploadId']],['01234567890',upload(1),upload(2)]);
    await settle(tester,editable('captain-vehicle-make'));
    for(final e in {'make':'هيونداي','model':'أكسنت','plate':'12345','year':'2021'}.entries){
      await tester.enterText(find.byKey(ValueKey('design-field-captain-vehicle-${e.key}')),e.value);
    }
    expect(find.text('كورولا'),findsNothing);
    await tapKey(tester,'captain-25-fig-32:2716');
    await settle(tester,find.byKey(const ValueKey('vehicle-color')));
    await tester.enterText(find.byKey(const ValueKey('vehicle-color')),'أبيض');await tester.pump();
    await tester.tap(find.byKey(const ValueKey('vehicle-details-save')));
    await settle(tester,find.byKey(const ValueKey('screen-16')));
    final saves=sent.where((r)=>r.method=='PUT').toList();
    expect(saves,hasLength(1));expect(saves.single.headers['if-match'],'"1"');
    expect(jsonDecode(saves.single.body),containsPair('seats',4));
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });
}
