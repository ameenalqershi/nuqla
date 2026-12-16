import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,jsonResponse,tapKey;
import 'control_trip_original_runtime_test.dart' show actualTrip,controlSession,permissions,ready,tripId;
import 'control_reassignment_original_runtime_test.dart' show changed,problem;

const grants=[...permissions,'trp-02.quoteCancellation','trp-01.transitionTrip'];
const quoteId='b1111111-1111-4111-8111-111111111111';
const row='control-40-local-5-69-20-272',proceed='control-40-local-5-69-20-754';

void main(){
  late Trip trip;
  late List<http.Request> commands;
  late int quotes;
  late Future<http.Response> Function() cancel;
  Future<void> open(WidgetTester tester,List<String> sessionGrants)async{
    trip=actualTrip();commands=[];quotes=0;
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'control',enableControlTripRead:true,enableControlCancellation:true,
      operatorCancellationReasons:const {'rider_request':'طلب الراكب','captain_issue':'مشكلة لدى الكابتن'},
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=controlSession(sessionGrants),
      transport:MockClient((r)async{
        const base='/api/v1/trips/$tripId';
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(items:[trip]).toJson());
        if(r.url.path==base)return jsonResponse(trip.toJson());
        if(r.url.path=='$base/cancellation-quote'){
          quotes++;expect(jsonDecode(r.body),{'reasonCode':'captain_issue'});
          return jsonResponse(CancellationQuote(id:quoteId,tripId:tripId,reasonCode:'captain_issue',
            fee:const Money(minorUnits:0,currency:'YER'),currency:'YER',canCancel:true,tripVersion:trip.version,
            expiresAt:DateTime.now().toUtc().add(const Duration(minutes:2))).toJson());
        }
        if(r.url.path=='$base/actions'){commands.add(r);return cancel();}
        throw StateError('Unexpected request ${r.url.path}');
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:1,dependencies:deps));
    await ready(tester,find.byKey(const ValueKey('screen-1')));
    await tapKey(tester,'control-01-fig-19:2427');
    await ready(tester,find.byKey(const ValueKey('control-03-fig-19:2208')));
    await tapKey(tester,'control-03-fig-19:2208');
    await ready(tester,find.byKey(const ValueKey('screen-4')));
    await tapKey(tester,'control-04-fig-19:2218');
    await ready(tester,find.byKey(const ValueKey('screen-40')));
  }
  Future<void> quote(WidgetTester tester)async{
    await tapKey(tester,row);
    await ready(tester,find.text('مشكلة لدى الكابتن'));
    await tester.tap(find.text('مشكلة لدى الكابتن'));
    await ready(tester,find.text('مشكلة لدى الكابتن • دون رسوم'));
  }

  testWidgets('original control 40 quotes, confirms and retries cancellation with one key',(tester)async{
    await open(tester,grants);
    var attempts=0;
    cancel=()async{
      if(++attempts==1)throw http.ClientException('reply lost');
      trip=Trip.fromJson({...changed(trip,status:'cancelled',version:3).toJson(),'cancellationReasonCode':'captain_issue'});
      return jsonResponse(trip.toJson());
    };
    expect(find.text('يتطلب سبباً'),findsOneWidget);expect(find.text('متابعة الإجراء'),findsOneWidget);
    await quote(tester);
    expect(quotes,1);expect(commands,isEmpty);
    expect(find.text('تأكيد الإلغاء'),findsOneWidget);
    await tapKey(tester,proceed);
    await ready(tester,find.text('إعادة المحاولة'));
    expect(find.byKey(const ValueKey(row)),findsNothing);
    await tapKey(tester,proceed);
    await ready(tester,find.text('NU-ACTUAL • ملغاة'));
    expect(commands,hasLength(2));
    for(final r in commands){
      expect(jsonDecode(r.body),{'action':'cancel','reasonCode':'captain_issue','cancellationQuoteId':quoteId});
      expect(r.headers['if-match'],'"2"');
      expect(r.headers['idempotency-key'],commands.first.headers['idempotency-key']);
    }
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('a refused cancellation discards the quote and shows the current trip',(tester)async{
    await open(tester,grants);
    cancel=()async{
      trip=Trip.fromJson({...trip.toJson(),'version':3,'status':'inProgress',
        'startedAt':DateTime.now().toUtc().toIso8601String()});
      return problem(409,'invalid_trip_transition','لا يمكن إلغاء الرحلة في حالتها الحالية');
    };
    await quote(tester);await tapKey(tester,proceed);
    await ready(tester,find.text('لا يمكن إلغاء الرحلة في حالتها الحالية'));
    expect(find.text('تأكيد الإلغاء'),findsNothing);
    expect(find.byKey(const ValueKey(row)),findsNothing);
    expect(commands,hasLength(1));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('cancellation needs both permissions and never opens the sample workflow',(tester)async{
    await open(tester,[...permissions,'trp-02.quoteCancellation']);
    expect(find.byKey(const ValueKey(row)),findsNothing);
    expect(find.text('يتطلب سبباً'),findsNothing);expect(quotes,0);
    await tester.pumpWidget(const SizedBox());
  });
}
