import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';

/// The control screens that only staff open: reports, analytics, the live fleet, the audit log,
/// the system settings and status, and a customer's account. Each test continues where the one
/// before it stopped: the owner signs in once and the app keeps the session.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, control = Phone.none;
  const riderName = 'راكب الرقابة', captainName = 'كابتن الرقابة';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 10));

  /// Closes the apps and opens them again, on any screen.
  Future<void> reopen(WidgetTester tester, {int? r, int? c, int? o}) async {
    final old = [rider, captain, control];
    rider = Phone('rider', again: rider);
    captain = Phone('captain', again: captain);
    control = Phone('control', again: control);
    await tester.show([rider, captain, control], screens: {rider: ?r, captain: ?c, control: ?o});
    for (final p in old) {
      p.dispose();
    }
  }

  /// The server answered [method] on a path containing [part] since the [from]th exchange.
  bool answeredSince(Phone phone, int from, String method, String part) =>
      phone.seen.skip(from).any((e) => e.method == method && e.path.contains(part) && e.status >= 200 && e.status < 300);

  Future<void> answered(WidgetTester tester, Phone phone, String method, String part, {int from = 0}) => tester.until(
    () => answeredSince(phone, from, method, part), '$method $part', on: phone);

  void trace(Phone phone, String label) => debugPrint('[$label] on ${phone.open}: '
      '${phone.seen.reversed.take(6).map((e) => '${e.method} ${e.path} ${e.status}').join(', ')}');

  /// Screens 26, 9 and 10: the customer's file.
  Future<void> openCustomer(WidgetTester tester, Phone desk) async {
    await tester.touch(desk, 'control-26-fig-19:2370');
    await tester.seeScreen(desk, 9);
    await answered(tester, desk, 'GET', '/riders');
    await tester.see(desk, desk.text(riderName));
    await tester.touch(desk, 'control-09-fig-19:2250');
    await tester.seeScreen(desk, 10);
    await tester.see(desk, desk.containing(riderName));
  }

  /// Screen 39 to 48: a week's suspension for misconduct, refused first without a reason.
  Future<void> reviewSuspension(WidgetTester tester, Phone desk) async {
    await tester.touch(desk, 'control-10-fig-19:2262');
    await tester.seeScreen(desk, 39);
    await tester.touch(desk, 'control-39-local-1-48-20-754');
    await tester.seeRefused(desk, 'اختر السبب والمدة');
    expect(desk.screen(48).evaluate(), isEmpty);
    await tester.touch(desk, 'control-39-reason');
    await tester.choose(desk, 'سلوك غير لائق');
    await tester.touch(desk, 'control-39-period');
    await tester.choose(desk, '7 أيام');
    await tester.write(desk, 'control-account-notes', 'شكوى موثقة');
    await tester.touch(desk, 'control-39-local-1-48-20-754');
    await tester.seeScreen(desk, 48);
    await tester.see(desk, desk.text('تعليق حساب عميل'));
  }

  setUp(() {
    if (skip == null && rider == Phone.none) (rider, captain, control) = (Phone('rider'), Phone('captain'), Phone('control'));
  });

  testWidgets('the owner reads every report, narrows the trips report to a city and a week, and reads it again',
      (tester) async {
    await tester.show([rider, captain, control]);
    await tester.ownerSignsIn(control);

    await tester.touch(control, 'control-01-fig-19:2429');
    await tester.seeScreen(control, 22);
    for (final (button, screen, path, figure, back) in [
      ('control-22-fig-32:2852', 45, '/reports/trips/summary', 'إجمالي الرحلات', 'control-45-fig-19:2635'),
      ('control-22-fig-32:2854', 46, '/reports/revenue/summary', 'الإيرادات الإجمالية', 'control-46-fig-19:2637'),
      ('control-22-fig-32:2856', 71, '/reports/captains/summary', 'الكباتن النشطون', 'control-71-fig-32:3018'),
      ('control-22-fig-32:2858', 72, '/reports/riders/summary', 'العملاء النشطون', 'control-72-fig-32:3020'),
      ('control-22-fig-32:2860', 73, '/reports/payments/summary', 'العمليات الناجحة', 'control-73-fig-32:3022'),
    ]) {
      final from = control.seen.length;
      await tester.touch(control, button);
      await tester.seeScreen(control, screen);
      await answered(tester, control, 'POST', path, from: from);
      await tester.see(control, control.text(figure));
      // Nothing failed: no dash where a figure of an empty platform is zero.
      expect(control.seen.skip(from).where((e) => e.status >= 400), isEmpty);
      await tester.touch(control, back);
      await tester.seeScreen(control, 22);
    }

    // The trips report for the last 30 days in every city, then filtered on screen 36.
    await tester.touch(control, 'control-22-fig-32:2852');
    await tester.seeScreen(control, 45);
    await tester.see(control, control.text('آخر 30 يومًا • كل المدن المتاحة لك'));
    await tester.touch(control, 'control-45-fig-19:2418');
    await tester.seeScreen(control, 36);
    var from = control.seen.length;
    await tester.touch(control, 'control-36-report-city');
    await answered(tester, control, 'GET', '/cities', from: from);
    await tester.choose(control, 'صنعاء');
    await tester.touch(control, 'control-36-report-period');
    await tester.choose(control, 'آخر 7 أيام');
    await tester.see(control, control.text('آخر 7 أيام'));
    from = control.seen.length;
    await tester.touch(control, 'control-36-fig-32:2886');
    await tester.seeScreen(control, 45);
    await answered(tester, control, 'POST', '/reports/trips/summary', from: from);
    await tester.see(control, control.text('آخر 7 أيام • صنعاء'));
  }, skip: skip != null, timeout: long);

  testWidgets('analytics, the demand forecast and the live fleet read an empty platform as empty', (tester) async {
    await reopen(tester, o: 1);
    await tester.touch(control, 'control-01-fig-19:2390');
    await tester.seeScreen(control, 27);
    await answered(tester, control, 'GET', '/dashboard/analytics');
    await tester.see(control, control.text('معدل إتمام الرحلات'));
    await tester.see(control, control.text('لا تقييمات بعد'));
    final from = control.seen.length;
    await tester.touch(control, 'control-27-fig-32:2842');
    await tester.seeScreen(control, 29);
    await answered(tester, control, 'GET', '/demand-forecast', from: from);
    await tester.see(control, control.text('لا رحلات سابقة كافية للتوقع'));
    trace(control, 'forecast');
    await tester.touch(control, 'control-29-fig-19:2577');
    await tester.seeScreen(control, 27);

    await reopen(tester, o: 1);
    await tester.touch(control, 'control-01-fig-19:2386');
    await tester.seeScreen(control, 2);
    await answered(tester, control, 'GET', '/fleet/snapshot');
    await tester.see(control, control.text('0 متاح • 0 في رحلة • 0 غير متصل'));
    await tester.touch(control, 'control-02-fig-32:2824');
    await tester.seeScreen(control, 67);
    await answered(tester, control, 'GET', '/captains');
    await tester.see(control, control.text('لا توجد نتائج'));
  }, skip: skip != null, timeout: long);

  testWidgets('the audit log names who changed a price, with the value before and after', (tester) async {
    await reopen(tester, o: 26);
    await tester.touch(control, 'control-26-fig-19:2380');
    await tester.seeScreen(control, 24);
    await answered(tester, control, 'GET', '/audit');
    await tester.see(control, control.containing('إدارة الخادم •'));
    // The whole log is a list of rows drawn as the original rows; the first is the newest event.
    final first = find
        .descendant(
          of: control.key('audit-list'),
          matching: find.byWidgetPredicate((w) => w.key is ValueKey<String> && (w.key! as ValueKey<String>).value.startsWith('audit-row-')),
        )
        .first;
    expect(first.evaluate(), isNotEmpty);
    final title = tester.widget<Text>(find.descendant(of: first, matching: find.byType(Text)).first).data!;
    final from = control.seen.length;
    await tester.touchOn(control, first);
    await tester.seeScreen(control, 75);
    await tester.until(() => control.seen.skip(from).any((e) => RegExp(r'/audit/[0-9a-f-]{36}$').hasMatch(e.path) && e.status == 200),
        'the event', on: control);
    await tester.see(control, control.text('تفاصيل حدث التدقيق'));
    await tester.see(control, control.text('إدارة الخادم'));
    await tester.see(control, control.text(title));
    await tester.touch(control, 'control-75-value-after');
    await tester.see(control, control.containing('بعد:'));
    // The server made it: no person changed it before, so the old value is empty.
    expect(control.containing('قبل:\n—').evaluate(), isNotEmpty, reason: control.shown);
    await tester.touchOn(control, control.text('إغلاق'));
    await tester.until(() => control.containing('بعد:').evaluate().isEmpty, 'the dialog to close', on: control);
    // Back to the log as it was left: the same rows, not read again.
    final back = control.seen.length;
    await tester.touch(control, 'control-75-fig-32:2964');
    await tester.seeScreen(control, 24);
    await tester.see(control, control.text(title));
    expect(control.seen.skip(back).where((e) => e.path.endsWith('/audit')), isEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('system settings open the service status, and the security policy', (tester) async {
    await reopen(tester, o: 26);
    await tester.touch(control, 'control-26-fig-32:2812');
    await tester.seeScreen(control, 25);
    var from = control.seen.length;
    await tester.touch(control, 'control-25-fig-19:2366');
    await tester.seeScreen(control, 47);
    await answered(tester, control, 'GET', '/system/status', from: from);
    await tester.see(control, control.text('خدمة الحجز'));
    expect(control.text('متاحة').evaluate(), isNotEmpty, reason: control.shown);
    await tester.see(control, control.text('لا أعطال منذ تشغيل الخادم'));
    await tester.touch(control, 'control-47-fig-19:2639');
    await tester.seeScreen(control, 25);
    // Payments are off in this release: the gateway is not offered.
    await tester.touch(control, 'control-25-fig-32:2864');
    await tester.see(control, control.text('هذه العملية غير متاحة بعد'));
    expect(control.screen(74).evaluate(), isEmpty);
    from = control.seen.length;
    await tester.touch(control, 'control-25-fig-32:2868');
    await tester.seeScreen(control, 66);
    await tester.settled([control]);
    trace(control, 'security from 25');
  }, skip: skip != null, timeout: long);

  testWidgets('a waiting trip shows its history to staff, from the trip and from its management page', (tester) async {
    await reopen(tester, o: 1);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerApproves(control, captainName);
    await reopen(tester, c: 53);
    await tester.captainGoesOnline(captain);
    await tester.riderBooks(rider, newName: riderName);
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await tester.seeScreen(captain, 3);

    await reopen(tester, o: 3);
    await tester.touch(control, 'control-03-fig-19:2208');
    await tester.seeScreen(control, 4);
    var from = control.seen.length;
    await tester.touch(control, 'control-04-fig-32:2846');
    await tester.seeScreen(control, 69);
    await tester.see(control, control.containing('الرحلة NU-'));
    await tester.see(control, control.text('تم الحجز'));
    await tester.see(control, control.text('قبول الكابتن'));
    expect(control.seen.skip(from).where((e) => e.status >= 400), isEmpty);
    await tester.touch(control, 'control-69-fig-32:3014');
    await tester.seeScreen(control, 4);
    await tester.touch(control, 'control-04-fig-19:2218');
    await tester.seeScreen(control, 40);
    from = control.seen.length;
    await tester.touch(control, 'control-40-fig-32:2848');
    await tester.seeScreen(control, 69);
    await tester.see(control, control.containing('الرحلة NU-'));
    await tester.settled([control]);
    expect(control.seen.skip(from).where((e) => e.status >= 400), isEmpty);
    await tester.touch(control, 'control-69-fig-32:3014');
    await tester.seeScreen(control, 40);

    // The only captain is the one on the trip: nobody can take it over.
    from = control.seen.length;
    await tester.touch(control, 'control-40-fig-19:2220');
    await tester.seeScreen(control, 5);
    await tester.see(control, control.text('لا يوجد كباتن مؤهلون الآن'));
    // Nothing to choose: the app does not offer the confirmation, and nothing was sent.
    await tester.settled([control]);
    expect(control.key('control-05-fig-19:2228').evaluate(), isEmpty, reason: control.shown);
    expect(control.key('control-05-candidate-0').evaluate(), isEmpty);
    expect(control.seen.skip(from).where((e) => e.method != 'GET'), isEmpty);
    expect(answeredSince(control, from, 'GET', '/candidates'), isTrue);
    tester.refusedHere(control, 'a reassignment with no captain to take the trip');
    await tester.touch(control, 'control-05-fig-19:2529');
    await tester.seeScreen(control, 40);

    // A customer on a trip cannot be suspended: the server refuses, and the desk says why.
    await reopen(tester, o: 26);
    await openCustomer(tester, control);
    await reviewSuspension(tester, control);
    final at = control.seen.length;
    await tester.touch(control, 'control-48-fig-32:2890');
    await tester.until(() => control.seen.skip(at).any((e) => e.method == 'POST' && e.path.endsWith('/account-actions')),
        'the suspension to be answered', on: control);
    final refused = control.seen.skip(at).firstWhere((e) => e.method == 'POST');
    expect(refused.status, 409, reason: '$refused');
    expect(refused.body, contains('لدى العميل رحلة'));
    await tester.seeRefused(control, 'لدى العميل رحلة');
    await tester.settled([control]);
    expect(control.screen(55).evaluate(), isEmpty);
    expect(control.screen(48).evaluate(), isNotEmpty);

    // Staff cancel the trip.
    await reopen(tester, o: 3);
    await tester.touch(control, 'control-03-fig-19:2208');
    await tester.seeScreen(control, 4);
    await tester.touch(control, 'control-04-fig-19:2218');
    await tester.seeScreen(control, 40);
    await tester.touch(control, 'control-40-local-5-69-20-272');
    await tester.touchOn(control, control.text('قرار العمليات'));
    await tester.see(control, control.containing('دون رسوم'));
    await tester.touch(control, 'control-40-local-5-69-20-754');
    await answered(tester, control, 'POST', '/actions');
    expect(control.seen.where((e) => e.method == 'POST' && e.path.endsWith('/actions')).last.status, lessThan(300));
  }, skip: skip != null, timeout: long);

  testWidgets('a captain whose trip was cancelled owes nothing: his dues are empty and there is nothing to approve',
      (tester) async {
    await reopen(tester, o: 6);
    await tester.touch(control, 'control-06-fig-32:2820');
    await tester.seeScreen(control, 67);
    await tester.touchOn(control, control.text(captainName));
    await tester.seeScreen(control, 7);
    await tester.see(control, control.containing(captainName));
    final from = control.seen.length;
    await tester.touch(control, 'control-07-fig-32:2850');
    await tester.seeScreen(control, 70);
    await answered(tester, control, 'GET', '/settlements', from: from);
    await tester.settled([control]);
    expect(control.seen.skip(from).where((e) => e.status >= 400), isEmpty);
    trace(control, 'dues');
    // Approving a settlement that does not exist: the app says so and opens nothing.
    final none = control.seen.length;
    await tester.touch(control, 'control-70-fig-32:2954');
    await tester.seeRefused(control, 'لا توجد تسوية مطلوبة من هذا الكابتن');
    expect(control.screen(33).evaluate(), isEmpty);
    expect(control.seen.skip(none).where((e) => e.method != 'GET'), isEmpty);
    await tester.touch(control, 'control-70-fig-32:3016');
    await tester.seeScreen(control, 7);
  }, skip: skip != null, timeout: long);

  testWidgets('a customer is suspended once: the review needs a reason, and a second desk cannot suspend again',
      (tester) async {
    final twin = Phone('control', again: control);
    await tester.show([rider, control, twin], screens: {control: 26, twin: 26});
    for (final desk in [control, twin]) {
      await openCustomer(tester, desk);
      await reviewSuspension(tester, desk);
    }
    final from = control.seen.length;
    await tester.touch(control, 'control-48-fig-32:2890');
    await tester.seeScreen(control, 55);
    expect(control.seen.skip(from).where((e) => e.method != 'GET' && e.status < 300), isNotEmpty);

    // The second desk reads the account again before acting, finds it suspended, and sends nothing.
    final late = twin.seen.length;
    await tester.touch(twin, 'control-48-fig-32:2890');
    await answered(tester, twin, 'GET', '/riders/', from: late);
    await tester.settled([twin]);
    expect(twin.seen.skip(late).where((e) => e.method != 'GET'), isEmpty);
    await tester.seeRefused(twin, 'تغيرت حالة الحساب');
    expect(twin.screen(55).evaluate(), isEmpty);
    await tester.pumpWidget(const SizedBox());
    twin.dispose();
  }, skip: skip != null, timeout: long);
}
