import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';

/// What staff decide, and what the rider and the captain then see on their own phones.
/// Each test continues where the one before it stopped.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, control = Phone.none;
  const riderName = 'راكب المكتب', captainName = 'كابتن المكتب';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 8));

  /// Closes the three apps and opens them again, on any screen.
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

  Future<void> answered(WidgetTester tester, Phone phone, String method, String path) => tester.until(
    () => phone.seen.any((e) => e.method == method && e.path.endsWith(path) && e.status < 300), '$method $path', on: phone);

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, captain, control) = (Phone('rider'), Phone('captain'), Phone('control'));
    }
  });

  testWidgets('a wrong code signs nobody in, and the rider may use another number', (tester) async {
    final phone = Phone('rider');
    await tester.show([phone]);
    final first = newNumber();
    await tester.touch(phone, 'rider-01-fig-19:1974');
    await tester.write(phone, 'phone', first);
    await tester.touch(phone, 'rider-11-fig-19:1976');
    await tester.seeScreen(phone, 12);
    final code = await Live.server.smsCode('+967$first');
    await tester.write(phone, 'otp', code == '111111' ? '222222' : '111111');
    await tester.touch(phone, 'rider-12-fig-19:1978');
    await tester.seeScreen(phone, 49);
    expect(phone.session, isNull);
    // Another code has to wait a minute, and it goes to the same number; the arrow leads to another number.
    await tester.touch(phone, 'rider-49-fig-32:2592');
    await tester.see(phone, phone.containing('يمكنك طلب رمز جديد بعد'));
    await tester.touch(phone, 'rider-49-fig-32:2648');
    await tester.seeScreen(phone, 12);
    await tester.touch(phone, 'rider-12-fig-19:2445');
    await tester.seeScreen(phone, 11);
    final second = newNumber();
    await tester.write(phone, 'phone', second);
    await tester.touch(phone, 'rider-11-fig-19:1976');
    await tester.seeScreen(phone, 12);
    await tester.write(phone, 'otp', await Live.server.smsCode('+967$second'));
    await tester.touch(phone, 'rider-12-fig-19:1978');
    await tester.seeScreen(phone, 2);
    expect(phone.session, isNotNull);
    await tester.pumpWidget(const SizedBox());
    phone.dispose();
  }, skip: skip != null, timeout: long);

  testWidgets('the captain refuses an offer and staff cancel the trip nobody took', (tester) async {
    await tester.show([rider, captain, control]);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerSignsIn(control);
    await tester.ownerApproves(control, captainName);
    await reopen(tester, c: 53);
    await tester.captainGoesOnline(captain);
    await tester.riderBooks(rider, newName: riderName);

    // A reason is needed before the offer can be refused.
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-32:2696');
    await tester.seeScreen(captain, 52);
    await tester.touch(captain, 'captain-52-local-2-None-20-120');
    await tester.touch(captain, 'captain-52-fig-32:2762');
    await tester.seeScreen(captain, 1);
    expect(captain.seen.any((e) => e.method == 'POST' && e.path.endsWith('/reject') && e.status < 300), isTrue);
    expect(rider.screen(32).evaluate(), isNotEmpty, reason: 'the rider still waits');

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
    await tester.until(() => rider.screen(32).evaluate().isEmpty, 'the rider to leave the search', on: rider);
  }, skip: skip != null, timeout: long);

  testWidgets('a rider saves the work address as work, not as home', (tester) async {
    await reopen(tester, r: 2);
    await tester.touch(rider, 'rider-02-fig-19:1986');
    await tester.seeScreen(rider, 15);
    await tester.touch(rider, 'design-select-address');
    await tester.write(rider, 'query', 'عدن');
    await tester.touch(rider, 'design-search-submit');
    await tester.touch(rider, 'rider-29-fig-19:2046');
    await tester.seeScreen(rider, 15);
    await tester.touch(rider, 'rider-15-fig-19:2040');
    await answered(tester, rider, 'POST', '/me/places');
    // Read again from the server by a newly opened app.
    await reopen(tester, r: 21);
    await tester.see(rider, rider.text('العمل'));
    expect(rider.text('المنزل').evaluate(), isEmpty);
    expect(rider.containing('عدن').evaluate(), isNotEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('an emergency on a running trip reaches staff, who assign and close it', (tester) async {
    await reopen(tester, r: 2, c: 1, o: 1);
    await tester.riderBooks(rider);
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await tester.seeScreen(rider, 33);
    await reopen(tester, r: 41, o: 20);
    await tester.touch(rider, 'rider-41-fig-32:2602');
    await tester.touchOn(rider, rider.containing('إرسال بلاغ طوارئ'));
    await tester.see(rider, rider.containing('إلى فريق السلامة'));
    await tester.touchOn(rider, rider.text('إغلاق'));

    await reopen(tester, o: 20);
    await tester.touch(control, 'control-20-fig-19:2326');
    await tester.seeScreen(control, 21);
    await tester.see(control, control.text('بلاغ طوارئ'));
    await tester.touch(control, 'control-21-local-1-63-20-700');
    await tester.seeScreen(control, 63);
    await tester.touch(control, 'safety-decision');
    await tester.touchOn(control, control.text('إغلاق: تمت المعالجة'));
    await tester.write(control, 'safety-notes', 'الراكب بخير');
    await tester.touch(control, 'control-63-fig-32:2930');
    await tester.touch(control, 'change-send');
    await tester.see(control, control.containing('مغلق'));
  }, skip: skip != null, timeout: long);

  testWidgets('a price changes only after a new colleague, given that right, approves it', (tester) async {
    // The owner opens pricing to the operations role, then adds a person who holds it.
    await reopen(tester, o: 23);
    await tester.see(control, control.text('مشرف العمليات'));
    await tester.touch(control, 'control-23-fig-19:2348');
    await tester.touch(control, 'staff-role-permissions');
    await tester.seeScreen(control, 44);
    await tester.touch(control, 'control-44-group-2');
    await tester.touch(control, 'control-44-fig-32:2972');
    await tester.seeScreen(control, 49);
    expect(control.seen.where((e) => e.method == 'PUT' && e.path.contains('/staff/roles/') && e.status < 300), hasLength(1));

    await reopen(tester, o: 35);
    final email = 'desk${digits(6)}@live.test';
    await tester.write(control, 'control-staff-name', 'مدير التسعير');
    await tester.write(control, 'control-staff-email', email);
    for (final (key, choice) in [('control-35-role', 'مشرف العمليات'), ('control-35-city', 'صنعاء')]) {
      await tester.touch(control, key);
      await tester.touchOn(control, find.widgetWithText(ListTile, choice));
    }
    await tester.touch(control, 'control-35-fig-32:2884');
    await tester.see(control, control.key('staff-activation-code'));
    final code = tester.widget<SelectableText>(control.type(SelectableText)).data!;
    await tester.touchOn(control, control.text('تم'));
    await tester.seeScreen(control, 49);

    // The colleague activates the account on their own phone and signs in with their own authenticator.
    final colleague = Phone('control');
    const password = 'a long password for the desk';
    final desk = control;
    control = Phone('control', again: desk);
    await tester.show([control, colleague], screens: {control: 13});
    desk.dispose();
    await tester.write(colleague, 'admin-email', email);
    await tester.write(colleague, 'admin-secret', code);
    await tester.touch(colleague, 'control-38-fig-19:2412');
    await tester.see(colleague, colleague.key('staff-password'));
    for (final key in ['staff-password', 'staff-password-again']) {
      await tester.enterText(colleague.key(key), password);
    }
    await tester.touch(colleague, 'staff-activate');
    await tester.see(colleague, colleague.key('staff-activation-done'));
    final secret = tester.widget<SelectableText>(colleague.type(SelectableText)).data!;
    await tester.touch(colleague, 'staff-activation-done');
    await tester.write(colleague, 'admin-secret', password);
    await tester.touch(colleague, 'control-38-fig-19:2412');
    await tester.see(colleague, colleague.text('رمز تطبيق المصادقة'));
    await tester.write(colleague, 'admin-code', Live.totpNow(secret));
    await tester.touch(colleague, 'control-38-fig-19:2412');
    await tester.seeScreen(colleague, 1);

    // The owner proposes, and cannot approve the same proposal.
    await tester.touch(control, 'control-13-fig-19:2272');
    await tester.seeScreen(control, 30);
    await tester.write(control, 'control-pricing-detail-base', '450');
    await tester.touch(control, 'control-30-fig-32:2878');
    // Not tomorrow: a run that crosses midnight in Yemen would approve a start that has passed.
    await tester.touchOn(control, control.containing('بعد يومين •'));
    await tester.touch(control, 'change-send');
    await tester.seeScreen(control, 13);
    await tester.see(control, control.containing('بانتظار الاعتماد'));
    await tester.touch(control, 'control-13-fig-19:2272');
    await tester.seeScreen(control, 30);
    await tester.touch(control, 'control-30-fig-32:2878');
    await tester.pump(const Duration(seconds: 1));
    expect(control.key('change-approve').evaluate(), isEmpty);

    final again = Phone('control', again: colleague);
    await tester.show([again], screens: {again: 13});
    colleague.dispose();
    await tester.see(again, again.containing('بانتظار الاعتماد'));
    await tester.touch(again, 'control-13-fig-19:2272');
    await tester.seeScreen(again, 30);
    await tester.touch(again, 'control-30-fig-32:2878');
    await tester.see(again, again.containing('من 400 ر.ي إلى 450 ر.ي'));
    await tester.touch(again, 'change-approve');
    await tester.seeScreen(again, 49);
    expect(again.seen.where((e) => e.method == 'PUT' && e.path.contains('/pricing-rules/') && e.status < 300), hasLength(1));
    await tester.pumpWidget(const SizedBox());
    again.dispose();
  }, skip: skip != null, timeout: long);

  testWidgets('the owner changes the dispatch rules and the server keeps them', (tester) async {
    await reopen(tester, o: 14);
    await tester.touch(control, 'control-14-fig-19:2282');
    await tester.seeScreen(control, 31);
    await tester.until(() => control.key('design-field-rules-radius').evaluate().isNotEmpty, 'the radius', on: control);
    await tester.write(control, 'rules-radius', '4.5');
    await tester.touch(control, 'control-31-fig-32:2880');
    await tester.touch(control, 'change-save');
    await tester.seeScreen(control, 49);
    await reopen(tester, o: 14);
    await tester.see(control, control.containing('4.5 كم'));
  }, skip: skip != null, timeout: long);
}
