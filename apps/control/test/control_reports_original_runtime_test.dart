import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';
import 'original_runtime_test.dart' show MemoryVault,jsonResponse,tapKey;
import 'control_trip_original_runtime_test.dart' show controlSession,ready;

const city='d1000000-1111-4111-8111-111111111111';
const reads=['getDashboard','getAnalyticsSummary','getTripReport','getRevenueReport','getPaymentReport','getCaptainReport','getRiderReport'];
Money yer(int units)=>Money(minorUnits:units,currency:'YER');
Finder screen(int n)=>find.byKey(ValueKey('screen-$n'));
// The week ends on Thursday 17 December 2026 and peaks on its fourth day.
const week=[0,2,4,8,0,6,1];
String day(int i)=>'2026-12-${11+i}';

void main(){
  late List<http.Request> sent;
  const zones=[('a1000000-1111-4111-8111-111111111111','الأصبحي','low'),('a2000000-1111-4111-8111-111111111111','حدة','high')];
  var forecastCaptains=3;
  var fail=false;
  Future<void> open(WidgetTester tester,{List<String> operations=reads,int home=22})async{
    sent=[];fail=false;
    await tester.binding.setSurfaceSize(const Size(390,844));
    addTearDown(()=>tester.binding.setSurfaceSize(null));
    final deps=AppDependencies(role:'control',enableReportingDashboard:true,enableSupport:false,baseUri:Uri.parse('https://api.test'),
      vault:MemoryVault()..value=controlSession(['cus-02.listCities',for(final o in operations)'adm-01.$o']),
      transport:MockClient((r)async{
        sent.add(r);
        if(fail)return http.Response('',503);
        return jsonResponse(switch(r.url.path.replaceFirst('/api/v1/','')){
          'dashboard'=>OperationsDashboard(cityId:city,cityName:'صنعاء',generatedAt:DateTime.now().toUtc(),todayTrips:1,
            todayRevenue:yer(50000),availableCaptains:3,pendingTrips:2,openAlerts:1,pendingCaptainReviews:4,
            daily:[for(var i=0;i<7;i++)DailyEarnings(day:day(i),amount:yer(0),trips:week[i],onlineMinutes:0)]).toJson(),
          'dashboard/analytics'=>AnalyticsSummary(completionBasisPoints:9240,completionChangeBasisPoints:-150,averageWaitSeconds:270,
            waitChangeSeconds:0,cancellationBasisPoints:500,cancellationChangeBasisPoints:100,satisfactionRating:0,
            daily:[for(var i=0;i<7;i++)Metric(key:day(i),value:week[i].toDouble(),unit:'trips')]).toJson(),
          'demand-forecast'=>DemandForecast(cityId:city,generatedAt:DateTime.now().toUtc(),recommendedCaptainCount:forecastCaptains,
            peakFrom:DateTime.now().toUtc().add(const Duration(hours:1)),peakTo:DateTime.now().toUtc().add(const Duration(hours:4)),
            zones:[for(final (id,name,_) in zones)ZoneDemand(zoneId:id,zoneName:name,demand:'low',availableCaptains:1,pendingTrips:0)],
            forecastZones:[for(final (id,name,level) in zones)ForecastZone(zoneId:id,zoneName:name,demand:level,peakAt:DateTime.utc(2026,12,17,15))],
            historicalDaily:[for(var i=0;i<7;i++)DailyEarnings(day:day(i),amount:yer(0),trips:week[i],onlineMinutes:0)]).toJson(),
          'reports/trips/summary'=>const TripReportSummary(totalTrips:21,completedTrips:15,completedBasisPoints:7143,cancelledTrips:6,
            cancelledBasisPoints:2857,averagePickupSeconds:300,averageFare:Money(minorUnits:123400,currency:'YER'),topCityName:'صنعاء').toJson(),
          'reports/revenue/summary'=>RevenueReportSummary(grossRevenue:yer(900000),commission:yer(135000),captainPayable:yer(765000),
            electronicBasisPoints:0,cashBasisPoints:10000,refunds:yer(0)).toJson(),
          'reports/captains/summary'=>const CaptainReportSummary(activeCaptains:2,averageAcceptanceBasisPoints:8050,
            averageCancellationBasisPoints:0,averageRating:0,averageOnlineMinutes:390).toJson(),
          'reports/riders/summary'=>const RiderReportSummary(activeRiders:11,newRiders:7,retentionBasisPoints:3333,averageTrips:1.9,complaints:2).toJson(),
          'reports/payments/summary'=>PaymentReportSummary(successBasisPoints:9300,pendingCount:8,failedCount:0,refunds:yer(0),reconciliationMismatchCount:0).toJson(),
          'cities'=>const CityPage(items:[City(id:city,name:'صنعاء',enabled:true)]).toJson(),
          final path=>throw StateError('Unexpected $path'),
        });
      }));
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role:'control',screens:nuqlaScreens,start:38,home:home,dependencies:deps));
    await ready(tester,screen(home));
  }
  Future<void> choose(WidgetTester tester,String action,String option)async{
    await tapKey(tester,action);
    await ready(tester,find.widgetWithText(ListTile,option));
    await tester.tap(find.widgetWithText(ListTile,option));await tester.pumpAndSettle();
  }
  Future<void> back(WidgetTester tester,int from)async{
    Navigator.of(tester.element(screen(from))).pop();await tester.pumpAndSettle();
  }
  void chart(WidgetTester tester){
    for(var i=0;i<7;i++){
      final bar=tester.getRect(find.byKey(ValueKey('report-bar-$i')));
      expect(bar.height,closeTo(105*week[i]/8,.01));
      if(week[i]>0)expect(bar.width,closeTo(34.29,.01));
    }
    // Friday first, Thursday last.
    final letters=['ج','س','ح','ن','ث','ر','خ'];
    for(var i=0;i<7;i++)expect(tester.getCenter(find.text(letters[i])).dx,closeTo(tester.getCenter(find.byKey(ValueKey('report-bar-$i'))).dx,18));
  }

  testWidgets('original 29 forecasts the peak from stored trips',(tester)async{
    addTearDown(()=>forecastCaptains=3);
    await open(tester,home:27,operations:[...reads,'getDemandForecast']);
    await tapKey(tester,'control-27-fig-32:2844');await ready(tester,screen(29));
    await ready(tester,find.text('تحتاج الذروة إلى 3 كابتن'));
    expect(find.text('طلب مرتفع • 18:00'),findsOneWidget);expect(find.text('طلب منخفض • 18:00'),findsOneWidget);
    expect(tester.getCenter(find.text('حدة')).dy,lessThan(tester.getCenter(find.text('الأصبحي')).dy));
    expect(find.text('السبعين'),findsNothing);expect(find.text('توجيه 25 كابتن'),findsNothing);
    chart(tester);
    await back(tester,29);
    // Without past trips there is nothing to foresee.
    forecastCaptains=0;
    await tapKey(tester,'control-27-fig-32:2844');
    await ready(tester,find.text('لا رحلات سابقة كافية للتوقع'));
    expect(find.text('لا توقع بعد'),findsNWidgets(2));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 29 needs its own permission',(tester)async{
    await open(tester,home:27);
    await tapKey(tester,'control-27-fig-32:2844');
    await ready(tester,find.text('ليست لديك صلاحية عرض توقع الطلب'));
    expect(screen(29),findsNothing);
    ScaffoldMessenger.of(tester.element(screen(27))).clearSnackBars();await tester.pumpAndSettle();
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 01 and 27 draw the real week over the sample bars',(tester)async{
    await open(tester,home:1);
    await ready(tester,find.text('رحلات آخر 7 أيام'));
    chart(tester);
    // Nothing happened yesterday: no invented percentage.
    expect(find.text('لا مقارنة بعد'),findsNWidgets(2));
    await tapKey(tester,'control-01-fig-19:2390');await ready(tester,screen(27));
    await ready(tester,find.text('92.4%'));
    chart(tester);
    for(final text in ['↓ 1.5%','4.5 دقيقة','دون تغيير','↑ 1%','لا تقييمات بعد','لا رحلات في الفترة'])expect(find.text(text),findsOneWidget,reason:text);
    expect(find.text('4.86'),findsNothing);
    await back(tester,27);
    expect(find.text('رحلات آخر 7 أيام'),findsOneWidget);
    expect(find.text('500.00 ر.ي'),findsOneWidget);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 22 opens every report with returned figures',(tester)async{
    await open(tester);
    for(final (action,number,texts) in [
      ('control-22-fig-32:2852',45,['21','15 • 71.4%','6 • 28.6%','5.0 دقيقة','1234.00 ر.ي','صنعاء']),
      ('control-22-fig-32:2854',46,['9000.00 ر.ي','1350.00 ر.ي','7650.00 ر.ي','0%','100%','0.00 ر.ي']),
      ('control-22-fig-32:2856',71,['2','80.5%','0%','—','6.5 ساعة خلال الفترة']),
      ('control-22-fig-32:2858',72,['11','7','33.3%','1.9','2']),
      ('control-22-fig-32:2860',73,['93%','8','0.00 ر.ي']),
    ]){
      await tapKey(tester,action);await ready(tester,screen(number));
      await ready(tester,find.text(texts.first));
      for(final text in texts)expect(find.text(text),findsAtLeastNWidgets(1),reason:'$number $text');
      await back(tester,number);
    }
    await tapKey(tester,'control-22-fig-32:2862');
    expect(screen(36),findsNothing);
    expect(tester.takeException(),isNull);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('original 36 narrows the open report by period and city',(tester)async{
    await open(tester);
    await tapKey(tester,'control-22-fig-32:2852');await ready(tester,find.text('21'));
    expect(find.text('آخر 30 يومًا • كل المدن المتاحة لك'),findsOneWidget);
    await tapKey(tester,'control-45-fig-19:2418');await ready(tester,screen(36));
    expect(find.text('CSV'),findsNothing);
    await choose(tester,'control-36-report-period','آخر 7 أيام');
    await choose(tester,'control-36-report-city','صنعاء');
    fail=true;
    await tapKey(tester,'control-36-fig-32:2886');
    expect(screen(36),findsOneWidget);
    fail=false;
    await tapKey(tester,'control-36-fig-32:2886');await ready(tester,find.text('آخر 7 أيام • صنعاء'));
    expect(screen(36),findsNothing);expect(find.text('21'),findsOneWidget);
    final body=jsonDecode(sent.last.body) as Map;
    expect(body['cityId'],city);
    expect(DateTime.parse(body['to'] as String).difference(DateTime.parse(body['from'] as String)),const Duration(days:7));
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('without the permission no figure is requested or shown',(tester)async{
    await open(tester,operations:const []);
    await tapKey(tester,'control-22-fig-32:2854');await ready(tester,screen(46));
    expect(find.text('YER 46.2M'),findsNothing);
    expect(find.text('—'),findsNWidgets(6));
    expect(sent,isEmpty);
    await tester.pumpWidget(const SizedBox());
  });
}
