import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';
import 'support/rider_steps.dart';

/// What the control room changes and what the rider and the captain then see. Two desks work side by side:
/// one proposes and the other approves, each from the page it already has open. Tests continue one another.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, owner = Phone.none, desk = Phone.none;
  const captainName = 'كابتن الإعدادات', deskName = 'مديرة الإعدادات';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 10)), soon = Duration(seconds: 20);

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, captain, owner, desk) = (Phone('rider'), Phone('captain'), Phone('control'), Phone('control'));
    }
  });

  /// The next test starts on the first page of every app, still signed in.
  Future<void> table(WidgetTester tester) async {
    final old = [rider, captain, owner, desk];
    rider = Phone('rider', again: rider);
    captain = Phone('captain', again: captain);
    owner = Phone('control', again: owner);
    desk = Phone('control', again: desk);
    await tester.show([rider, captain, owner, desk], screens: {captain: 1});
    for (final p in old) {
      p.dispose();
    }
    await tester.seeScreen(owner, 1);
    await tester.seeScreen(desk, 1);
    await tester.settled([rider, captain, owner, desk]);
  }

  /// Screens 2, 29 and 20, up to the categories with their fares.
  Future<void> fares(WidgetTester tester) async {
    await tester.opens(rider, 2);
    await tester.touch(rider, 'rider-02-fig-19:1982');
    await tester.write(rider, 'query', 'باب اليمن');
    await tester.touch(rider, 'design-search-submit');
    await tester.see(rider, rider.containing('باب اليمن، صنعاء'));
    await tester.touch(rider, 'rider-29-fig-19:2046');
    await tester.seeScreen(rider, 20);
    await tester.see(rider, rider.containing('الزبيري'));
    await tester.touch(rider, 'rider-20-fig-19:2038');
    await tester.seeScreen(rider, 4);
    await tester.settled([rider]);
  }

  testWidgets('a support number saved by the owner is the number the rider and the captain call', (tester) async {
    await tester.show([rider, captain, owner, desk]);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerSignsIn(owner);
    await tester.ownerApproves(owner, captainName);
    await tester.opens(owner, 23);
    await tester.ownerWidens(owner, 'control-23-fig-19:2348', [2, 5]);
    await tester.opens(owner, 35);
    await tester.ownerAddsColleague(owner, desk, name: deskName, role: 'مشرف العمليات');

    await tester.opens(owner, 25);
    await tester.touch(owner, 'control-25-fig-19:2358');
    await tester.choose(owner, 'بيانات الخدمة');
    await tester.choose(owner, 'رقم الدعم');
    await tester.pump(const Duration(milliseconds: 600));
    if (owner.text('إخفاء من التطبيقات').evaluate().isNotEmpty) await tester.choose(owner, 'تعديل');
    await tester.see(owner, owner.key('change-value'));
    await tester.enterText(owner.key('change-value'), '770000001');
    await tester.touch(owner, 'change-next');
    await tester.touch(owner, 'change-save');
    await tester.see(owner, owner.text('حُفظ التغيير'));

    // The rider's app was open before the number existed.
    await tester.opens(rider, 41);
    await tester.touch(rider, 'rider-41-fig-32:2602');
    await tester.touchOn(rider, rider.text('الاتصال بفريق الدعم'));
    await tester.settled([rider]);
    await tester.see(rider, rider.containing('+967770000001'));
    await tester.touchOn(rider, rider.text('اتصال'));
    await tester.until(() => rider.dialled.contains('+967770000001'), 'the call to support', on: rider);
    await tester.opens(captain, 53);
    await tester.captainGoesOnline(captain);
  }, skip: skip != null, timeout: long);

  testWidgets('an offer published by one desk reaches the open list of the rider, and leaves it when stopped', (tester) async {
    await table(tester);
    await tester.opens(rider, 40);
    await tester.see(rider, rider.text('لا توجد قسائم حالياً'));
    await tester.opens(owner, 18);
    await tester.touch(owner, 'control-18-fig-19:2316');
    await tester.seeScreen(owner, 32);
    await tester.write(owner, 'promo-code', 'together');
    await tester.touch(owner, 'promo-kind');
    await tester.touchOn(owner, owner.containing('مبلغ ثابت').last);
    await tester.write(owner, 'promo-value', '300');
    await tester.touch(owner, 'promo-end');
    await tester.pump(const Duration(milliseconds: 400));
    await tester.tap(find.text('OK').evaluate().isEmpty ? find.byType(TextButton).last : find.text('OK'));
    await tester.pump(const Duration(milliseconds: 400));
    await tester.touch(owner, 'control-32-fig-32:2882');
    await tester.touch(owner, 'change-publish');
    await tester.seeScreen(owner, 18);
    await tester.see(owner, owner.text('TOGETHER'));
    await tester.see(rider, rider.text('وصل عرض جديد'), within: soon);

    await tester.touch(owner, 'control-18-fig-19:2310');
    await tester.choose(owner, 'إيقاف العرض');
    await tester.touch(owner, 'change-toggle');
    await tester.see(owner, owner.text('أُوقف العرض'));
    await tester.until(() => rider.text('لا توجد قسائم حالياً').evaluate().isNotEmpty, 'the stopped offer to leave the page', on: rider, within: soon);
  }, skip: skip != null, timeout: long);

  testWidgets('a category renamed by two desks is renamed for the rider, and one switched off cannot be booked', (tester) async {
    await table(tester);
    await tester.opens(desk, 11);
    await tester.see(desk, desk.text('اقتصادي'));
    Future<void> change(Future<void> Function() edit, String line) async {
      await tester.opens(owner, 11);
      await tester.settled([owner]);
      await tester.touch(owner, 'control-11-fig-32:2832');
      await tester.seeScreen(owner, 59);
      await edit();
      await tester.touch(owner, 'control-59-fig-32:2922');
      await tester.touch(owner, 'change-send');
      await tester.see(owner, owner.containing('أُرسل التعديل'));
      // The colleague's open page learns of the proposal by itself.
      final asked = desk.seen.length;
      await tester.until(() => desk.seen.skip(asked).any((e) => e.path.endsWith('/vehicle-categories') && e.status == 200), 'the categories to be read again', on: desk);
      await tester.settled([desk]);
      await tester.touch(desk, 'control-11-fig-32:2832');
      await tester.seeScreen(desk, 59);
      await tester.touch(desk, 'control-59-fig-32:2922');
      await tester.see(desk, desk.containing(line));
      await tester.touch(desk, 'change-approve');
      await tester.seeScreen(desk, 49);
      await tester.opens(desk, 11);
    }

    await change(() => tester.write(owner, 'category-name', 'توفير'), 'توفير');
    await tester.until(() => desk.text('توفير').evaluate().isNotEmpty, 'the new name', on: desk);
    await fares(tester);
    await tester.see(rider, rider.text('توفير'));
    await tester.opens(owner, 13);
    await tester.see(owner, owner.text('توفير'));
    await change(() async {
      await tester.touch(owner, 'control-59-status');
      await tester.choose(owner, 'متوقفة');
    }, 'متوقفة');
    // The captain hears why no request comes, and is off duty until the category returns.
    // The server looks once a minute for captains who may no longer drive.
    await tester.seeScreen(captain, 21, within: const Duration(seconds: 100));
    await tester.opens(captain, 19);
    await tester.see(captain, captain.containing('توقفت فئة مركبتك مؤقتًا'), within: soon);
    await tester.opens(rider, 2);
    await tester.touch(rider, 'rider-02-fig-19:1982');
    await tester.write(rider, 'query', 'باب اليمن');
    await tester.touch(rider, 'design-search-submit');
    await tester.see(rider, rider.containing('باب اليمن، صنعاء'));
    await tester.touch(rider, 'rider-29-fig-19:2046');
    await tester.seeScreen(rider, 20);
    await tester.see(rider, rider.containing('الزبيري'));
    await tester.touch(rider, 'rider-20-fig-19:2038');
    await tester.settled([rider], quiet: const Duration(seconds: 2));
    // Nobody else drives: the rider hears that no car is there.
    await tester.seeScreen(rider, 42);
    await tester.see(rider, rider.containing('لا يتوفر كابتن بالقرب منك'));
    await change(() async {
      await tester.touch(owner, 'control-59-status');
      await tester.choose(owner, 'مفعلة');
    }, 'مفعلة');
    await tester.see(captain, captain.text('عادت فئة مركبتك'), within: soon);
    await tester.opens(captain, 53);
    await tester.captainGoesOnline(captain);
    await fares(tester);
    await tester.see(rider, rider.containing('800 ر.ي'));
  }, skip: skip != null, timeout: long);

  testWidgets('a zone drawn by one desk and approved by the other joins the map, and is changed again', (tester) async {
    await table(tester);
    await tester.opens(desk, 12);
    await tester.settled([desk]);
    await tester.opens(owner, 12);
    await tester.settled([owner]);
    await tester.touch(owner, 'control-12-fig-19:2270');
    await tester.seeScreen(owner, 37);
    await tester.write(owner, 'zone-name', 'أ منطقة المطار');
    await tester.touch(owner, 'control-37-fig-32:2888');
    await tester.see(owner, owner.key('change-value'));
    await tester.enterText(owner.key('change-value'), '15.60, 44.30\n15.60, 44.34\n15.64, 44.34\n15.64, 44.30');
    await tester.touch(owner, 'change-next');
    await tester.touch(owner, 'change-send');
    await tester.see(owner, owner.containing('أُرسل الاقتراح'));
    await tester.see(desk, desk.text('أ منطقة المطار'), within: soon);
    await tester.touch(desk, 'control-12-fig-19:2264');
    await tester.seeScreen(desk, 37);
    await tester.touch(desk, 'control-37-fig-32:2888');
    await tester.touch(desk, 'change-approve');
    await tester.seeScreen(desk, 49);
    await tester.answered(desk, 'POST', '/zones');

    // The desk that approved now proposes, and the owner approves from the open page.
    await tester.opens(desk, 12);
    await tester.settled([desk]);
    await tester.touch(desk, 'control-12-fig-19:2264');
    await tester.seeScreen(desk, 37);
    await tester.write(desk, 'zone-name', 'أ منطقة مطار صنعاء');
    await tester.touch(desk, 'control-37-fig-32:2888');
    await tester.touch(desk, 'change-send');
    await tester.see(desk, desk.containing('أُرسل الاقتراح'));
    await tester.see(owner, owner.containing('تعديل بانتظار الاعتماد'), within: soon);
    await tester.touch(owner, 'control-12-fig-19:2264');
    await tester.seeScreen(owner, 37);
    await tester.touch(owner, 'control-37-fig-32:2888');
    await tester.touch(owner, 'change-approve');
    await tester.seeScreen(owner, 49);
    await tester.answered(owner, 'PUT', '/zones/');
    await tester.see(desk, desk.text('أ منطقة مطار صنعاء'), within: soon);
  }, skip: skip != null, timeout: long);

  testWidgets('a fare approved by two desks is the fare the rider is asked for once it starts', (tester) async {
    await table(tester);
    await tester.opens(desk, 13);
    await tester.settled([desk]);
    await tester.opens(owner, 13);
    await tester.settled([owner]);
    await tester.touch(owner, 'control-13-fig-19:2272');
    await tester.seeScreen(owner, 30);
    await tester.write(owner, 'control-pricing-detail-minimum', '850');
    await tester.touch(owner, 'control-30-fig-32:2878');
    await tester.touchOn(owner, owner.containing('بعد يومين •'));
    await tester.touch(owner, 'change-send');
    await tester.seeScreen(owner, 13);
    await tester.see(desk, desk.containing('بانتظار الاعتماد'), within: soon);
    await tester.touch(desk, 'control-13-fig-19:2272');
    await tester.seeScreen(desk, 30);
    await tester.touch(desk, 'control-30-fig-32:2878');
    await tester.see(desk, desk.containing('من 800 ر.ي إلى 850 ر.ي'));
    await tester.touch(desk, 'change-approve');
    await tester.seeScreen(desk, 49);
    await tester.until(() => owner.containing('بانتظار الاعتماد').evaluate().isEmpty, 'the approval on the open page', on: owner, within: soon);

    await fares(tester);
    await tester.see(rider, rider.containing('800 ر.ي'));
    await tester.passes(const Duration(days: 2));
    // The staff session is shorter than two days; the rider's is not.
    await tester.seeScreen(owner, 38, within: soon);
    await tester.seeScreen(desk, 38, within: soon);
    // The captain stays available without a press: the phone says again where it is.
    final before = captain.seen.length;
    await tester.until(() => captain.seen.skip(before).any((e) => e.path.endsWith('/captains/me/location') && e.status == 204), 'the phone to report where it is', on: captain);
    await fares(tester);
    await tester.see(rider, rider.containing('850 ر.ي'));
  }, skip: skip != null, timeout: long);
}
