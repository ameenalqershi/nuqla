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

const grants=[...permissions,'trp-01.transitionTrip'];
const proceed='control-40-local-5-69-20-754';
const label='إنهاء بالأجرة المقدّرة';

/// Staff completion of a stuck running trip on the original control 40: the
/// same «متابعة الإجراء» slot, a confirmation first, the server decides.
void main(){
  late Trip trip;
  late List<http.Request> commands;
  late Future<http.Response> Function() complete;
  Future<void> open(WidgetTester tester,List<String> sessionGrants)async{
    final started=DateTime.now().toUtc().subtract(const Duration(minutes:20));
    trip=Trip.fromJson({...changed(actualTrip(),status:'inProgress',version:4).toJson(),
      'arrivedAt':started.toIso8601String(),'startedAt':started.toIso8601String()});
    commands=[];
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'control',enableControlTripRead:true,
      baseUri:Uri.parse('https://api.test'),vault:MemoryVault()..value=controlSession(sessionGrants),
      transport:MockClient((r)async{
        const base='/api/v1/trips/$tripId';
        if(r.url.path=='/api/v1/trips')return jsonResponse(TripPage(items:[trip]).toJson());
        if(r.url.path==base)return jsonResponse(trip.toJson());
        if(r.url.path=='$base/actions'){commands.add(r);return complete();}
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

  testWidgets('a running trip offers completion at the estimate, confirms first and completes once',(tester)async{
    await open(tester,grants);
    complete=()async{
      trip=Trip.fromJson({...changed(trip,status:'completed',version:5).toJson(),
        'completedAt':DateTime.now().toUtc().toIso8601String(),'finalFare':trip.quote.amount.toJson(),'fareBasis':'estimated'});
      return jsonResponse(trip.toJson());
    };
    expect(find.text(label),findsOneWidget);
    expect(find.text('متابعة الإجراء'),findsNothing);
    await tapKey(tester,proceed);
    await ready(tester,find.byKey(const ValueKey('change-complete')));
    // Nothing is sent before the confirmation; cancelling the dialog sends nothing.
    await tester.tap(find.text('إلغاء'));await tester.pumpAndSettle();
    expect(commands,isEmpty);
    await tapKey(tester,proceed);
    await ready(tester,find.byKey(const ValueKey('change-complete')));
    await tester.tap(find.byKey(const ValueKey('change-complete')));
    await ready(tester,find.text('أُنهيت الرحلة بالأجرة المقدّرة'));
    expect(commands,hasLength(1));
    expect(jsonDecode(commands.single.body),{'action':'complete','reasonCode':'meter_unavailable'});
    expect(commands.single.headers['if-match'],'"4"');
    expect(commands.single.headers['idempotency-key'],isNotEmpty);
    // The refreshed trip is completed: the slot no longer offers the completion.
    await tester.pumpAndSettle();
    expect(find.text(label),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('the server refusal of a trip that is not stuck is shown and nothing changes',(tester)async{
    await open(tester,grants);
    const refusal='عدّاد الرحلة يعمل وموقع الكابتن حديث';
    complete=()async=>problem(409,'state_conflict',refusal);
    await tapKey(tester,proceed);
    await ready(tester,find.byKey(const ValueKey('change-complete')));
    await tester.tap(find.byKey(const ValueKey('change-complete')));
    await ready(tester,find.text(refusal));
    expect(commands,hasLength(1));
    expect(find.text(label),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('without trp-01.transitionTrip the slot keeps its original label and opens the history',(tester)async{
    await open(tester,permissions);
    expect(find.text(label),findsNothing);
    expect(find.text('متابعة الإجراء'),findsOneWidget);
    expect(commands,isEmpty);
    await tester.pumpWidget(const SizedBox());
  });
}
