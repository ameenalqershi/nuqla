import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,jsonResponse,tapKey;
import 'control_trip_original_runtime_test.dart' show controlSession,ready;
import 'control_reassignment_original_runtime_test.dart' show problem;

const grants=['cap-01.listCaptains','cap-01.listCaptainDocuments'];
String id(int n)=>'c$n'.padRight(8,'0')+'-1111-4111-8111-111111111111';
Captain captain(int n,{String status='approved',String availability='online',double? rating,bool vehicle=true})=>
  Captain(id:id(n),fullName:'كابتن رقم $n',phone:'+96770000000$n',status:status,availability:availability,
    version:3,rating:rating,vehicle:vehicle?Vehicle(id:id(n),captainId:id(n),categoryId:id(9),make:'Toyota',
      model:'Yaris',plate:'PL-$n',color:'أبيض',seats:4,status:'approved',version:1,manufactureYear:2020):null);

void main(){
  late List<Uri> reads;
  late Future<http.Response> Function(http.Request) reply;
  Future<void> open(WidgetTester tester,{List<String> session=grants})async{
    reads=[];
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'control',enableControlCaptains:true,
      documentKindLabels:const {'id':'الهوية الشخصية','license':'رخصة القيادة'},
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=controlSession(session),
      transport:MockClient((r)async{
        if(r.method!='GET')throw StateError('Unexpected method ${r.method}');
        if(!r.url.path.startsWith('/api/v1/captains'))throw StateError('Unexpected request ${r.url.path}');
        reads.add(r.url);return reply(r);
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:26,dependencies:deps));
    await ready(tester,find.byKey(const ValueKey('screen-26')));
    await tapKey(tester,'control-26-fig-19:2368');
    await ready(tester,find.byKey(const ValueKey('screen-6')));
  }
  Future<void> swipeNext(WidgetTester tester)async{
    await tester.fling(find.byKey(const ValueKey('screen-67')),const Offset(0,-200),1000);
    await tester.pumpAndSettle();
  }

  testWidgets('original 06, 67 and 07 show granted captains, paging and honest gaps',(tester)async{
    reply=(r)async{
      final second=r.url.queryParameters['cursor']!=null;
      return jsonResponse(CaptainPage(items:second?[captain(5,rating:4.2)]:
        [captain(1,rating:4.9),captain(2,availability:'busy'),captain(3,availability:'offline'),captain(4)],
        nextCursor:second?null:id(4).replaceAll('-','')).toJson());
    };
    await open(tester);
    expect(find.text('ضمن صلاحياتك'),findsNWidgets(2));
    for(final fixture in ['386 متصل الآن','12 بانتظار المراجعة','7 حسابات','متوسط 4.86']) {
      expect(find.text(fixture),findsNothing);
    }
    await tapKey(tester,'control-06-fig-32:2820');
    await ready(tester,find.text('كابتن رقم 1'));
    expect(reads.single.queryParameters,{'limit':'4','status':'approved'});
    expect(find.text('متاح • 4.9'),findsOneWidget);
    expect(find.text('في رحلة • بدون تقييم'),findsOneWidget);
    expect(find.text('غير متصل'),findsOneWidget);
    expect(find.text('سامي علي'),findsNothing);
    await ready(tester,find.text('اسحب لأعلى لعرض المزيد'));
    await swipeNext(tester);
    await ready(tester,find.text('كابتن رقم 5'));
    expect(reads.last.queryParameters['cursor'],id(4).replaceAll('-',''));
    expect(find.text('كابتن رقم 1'),findsNothing);
    expect(find.byKey(const ValueKey('control-67-fig-32:2940')),findsNothing);
    await tapKey(tester,'control-67-fig-32:2938');
    await ready(tester,find.byKey(const ValueKey('screen-7')));
    expect(find.text('كابتن رقم 5'),findsOneWidget);
    expect(find.text('Toyota Yaris'),findsOneWidget);
    expect(find.text('لوحة PL-5 • أبيض'),findsOneWidget);
    expect(find.text('4.2'),findsOneWidget);
    expect(find.text('YER 42,500'),findsNothing);
    expect(find.text('غير متاح'),findsNWidgets(2));
    expect(reads,hasLength(2));
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 68 and 08 show current documents and never decide blindly',(tester)async{
    reply=(r)async=>r.url.path.endsWith('/documents')?
      jsonResponse(DocumentPage(items:[
        Document(id:id(6),kind:'id',status:'pending',expiresAt:DateTime.utc(2028,3,4)),
        Document(id:id(7),kind:'license',status:'rejected',rejectionReason:'unclear')]).toJson()):
      jsonResponse(CaptainPage(items:[captain(1,status:'pending',availability:'offline',vehicle:false)]).toJson());
    await open(tester);
    await tapKey(tester,'control-06-fig-32:2822');
    await ready(tester,find.text('كابتن رقم 1'));
    expect(reads.single.queryParameters,{'limit':'3','status':'pending'});
    expect(find.text('C-1043 • محمد سالم'),findsNothing);
    await tapKey(tester,'control-68-fig-32:2948');
    await ready(tester,find.text('الهوية الشخصية'));
    expect(reads.last.path,'/api/v1/captains/${id(1)}/documents');
    expect(find.text('قيد المراجعة • حتى 2028/03/04'),findsOneWidget);
    expect(find.text('رخصة القيادة'),findsOneWidget);expect(find.text('مرفوضة'),findsOneWidget);
    expect(find.text('ملكية المركبة'),findsNothing);
    expect(find.text('عرض الملفات غير متاح بعد'),findsOneWidget);
    for(final button in ['control-08-fig-32:2828','control-08-fig-32:2826']){
      await tapKey(tester,button);await tester.pump();
      expect(find.text('قرار الوثائق يتطلب عرض الملف، وهو غير متاح بعد'),findsWidgets);
      expect(find.byKey(const ValueKey('screen-8')),findsOneWidget);
    }
    expect(reads,hasLength(2));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a slow drag turns the page too, and a decided captain leaves the list on the way back',(tester)async{
    var decided=false;
    reply=(r)async=>r.url.path.endsWith('/documents')?jsonResponse(const DocumentPage(items:[]).toJson()):
      jsonResponse(r.url.queryParameters['cursor']==null?
        CaptainPage(items:[captain(1,status:'pending',availability:'offline',vehicle:false)],nextCursor:id(1).replaceAll('-','')).toJson():
        CaptainPage(items:[if(!decided)captain(2,status:'pending',availability:'offline',vehicle:false)]).toJson());
    await open(tester);
    await tapKey(tester,'control-06-fig-32:2822');
    await ready(tester,find.text('كابتن رقم 1'));
    final finger=await tester.startGesture(const Offset(195,600));
    for(var i=1;i<=10;i++){await finger.moveBy(const Offset(0,-20),timeStamp:Duration(milliseconds:400*i));await tester.pump();}
    await finger.up(timeStamp:const Duration(milliseconds:4400));
    await ready(tester,find.text('كابتن رقم 2'));
    await tapKey(tester,'control-68-fig-32:2948');
    await ready(tester,find.byKey(const ValueKey('screen-8')));
    decided=true;
    Navigator.of(tester.element(find.byKey(const ValueKey('screen-8')))).pop();
    await tester.pumpAndSettle();
    // Nobody is left on the second page, so the first one is shown again.
    await ready(tester,find.text('كابتن رقم 1'));
    expect(find.text('كابتن رقم 2'),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a page emptied by the server recheck continues to the next one',(tester)async{
    reply=(r)async=>jsonResponse(r.url.queryParameters['cursor']==null?
      CaptainPage(items:const [],nextCursor:id(1).replaceAll('-','')).toJson():
      CaptainPage(items:[captain(2)]).toJson());
    await open(tester);
    await tapKey(tester,'control-06-fig-32:2820');
    await ready(tester,find.text('كابتن رقم 2'));
    expect(reads,hasLength(2));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 07 tells the whole vehicle, and a captain without one says so',(tester)async{
    reply=(r)async=>jsonResponse(CaptainPage(items:[captain(1),captain(2,vehicle:false)]).toJson());
    await open(tester);
    await tapKey(tester,'control-06-fig-32:2820');
    await ready(tester,find.text('كابتن رقم 1'));
    await tapKey(tester,'control-67-fig-32:2938');
    await ready(tester,find.byKey(const ValueKey('screen-7')));
    await tapKey(tester,'control-07-fig-19:2240');
    await ready(tester,find.text('Toyota Yaris 2020 • لوحة PL-1 • أبيض • 4 مقاعد'));
    expect(find.byKey(const ValueKey('screen-7')),findsOneWidget);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('without the captain list the filter and suspended accounts say why',(tester)async{
    for(final key in ['control-06-fig-32:2818','control-06-fig-19:2234']){
      await open(tester,session:const ['cap-01.listCaptainDocuments']);
      await tapKey(tester,key);
      await ready(tester,find.textContaining('خارج صلاحياتك'));
      expect(find.byKey(const ValueKey('screen-50')),findsOneWidget);
      expect(reads,isEmpty);
      await tester.pumpWidget(const SizedBox());
    }
  });

  testWidgets('missing grants, refusals and mislabelled captains show no personal data',(tester)async{
    reply=(r)async=>problem(403,'forbidden','غير مخول');
    await open(tester,session:const ['cap-01.listCaptainDocuments']);
    expect(find.text('ضمن صلاحياتك'),findsNothing);
    await tapKey(tester,'control-06-fig-32:2820');
    await ready(tester,find.text('قائمة الكباتن غير متاحة'));
    expect(reads,isEmpty);
    await tester.pumpWidget(const SizedBox());
    await open(tester);
    await tapKey(tester,'control-06-fig-32:2820');
    await ready(tester,find.text('تعذر تحميل الكباتن'));
    await tester.pumpWidget(const SizedBox());
    reply=(r)async=>jsonResponse(CaptainPage(items:[captain(1,status:'suspended')]).toJson());
    await open(tester);
    await tapKey(tester,'control-06-fig-32:2820');
    await ready(tester,find.text('تعذر تحميل الكباتن'));
    expect(find.text('كابتن رقم 1'),findsNothing);
    await tester.pumpWidget(const SizedBox());
  });
}
