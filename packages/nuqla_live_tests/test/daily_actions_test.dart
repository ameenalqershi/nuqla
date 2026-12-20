import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';

/// The smaller things people do between trips, each read back from the server by a newly opened app.
/// Each test continues where the one before it stopped.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, control = Phone.none;
  const riderName = 'راكب اليوم', captainName = 'كابتن اليوم';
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

  Future<void> answered(WidgetTester tester, Phone phone, String method, String part) => tester.until(
    () => phone.seen.any((e) => e.method == method && e.path.contains(part) && e.status < 300), '$method $part', on: phone);

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, captain, control) = (Phone('rider'), Phone('captain'), Phone('control'));
    }
  });

  testWidgets('a rider and a captain complete their profiles', (tester) async {
    await tester.show([rider, captain, control]);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerSignsIn(control);
    await tester.ownerApproves(control, captainName);
    await reopen(tester, r: 13, c: 45);
    for (final (phone, name, save, next) in [
      (rider, riderName, 'rider-13-fig-32:2548', 8),
      (captain, captainName, 'captain-45-fig-32:2752', 15),
    ]) {
      await tester.until(() => phone.seen.any((e) => e.method == 'GET' && e.path.endsWith('/me') && e.status == 200), 'the profile', on: phone);
      await tester.write(phone, 'name', name);
      await tester.write(phone, 'email', 'not an address');
      await tester.touch(phone, save);
      await tester.see(phone, phone.text('أدخل بريدًا صحيحًا'));
      await tester.write(phone, 'email', '${phone.role}@live.test');
      await tester.write(phone, 'emergency', '771234567');
      await tester.touch(phone, save);
      await tester.seeScreen(phone, next);
    }
    await reopen(tester, r: 13, c: 45);
    for (final (phone, name) in [(rider, riderName), (captain, captainName)]) {
      await tester.see(phone, phone.text('${phone.role}@live.test'));
      expect(phone.text(name).evaluate(), isNotEmpty);
      expect(phone.containing('771234567').evaluate(), isNotEmpty);
    }
  }, skip: skip != null, timeout: long);

  testWidgets('a rider names another place and copies the invitation link', (tester) async {
    Future<void> address(int editor) async {
      await tester.seeScreen(rider, editor);
      await tester.touch(rider, 'design-select-address');
      await tester.write(rider, 'query', 'عدن');
      await tester.touch(rider, 'design-search-submit');
      await tester.touch(rider, 'rider-29-fig-19:2046');
      await tester.seeScreen(rider, editor);
    }

    await reopen(tester, r: 2);
    await tester.touch(rider, 'rider-02-fig-19:1984');
    await address(14);
    await tester.touch(rider, 'rider-14-fig-19:2036');
    await tester.seeScreen(rider, 21);
    await tester.touch(rider, 'rider-21-fig-19:2034');
    await address(16);
    await tester.write(rider, 'place-label', 'بيت الجد');
    await tester.touch(rider, 'rider-16-fig-19:2042');
    await tester.seeScreen(rider, 21);
    await reopen(tester, r: 21);
    await tester.see(rider, rider.text('بيت الجد'));
    expect(rider.text('المنزل').evaluate(), isNotEmpty);

    await reopen(tester, r: 28);
    await tester.touch(rider, 'rider-28-local-1-None-20-754');
    await tester.touchOn(rider, rider.text('نسخ الرابط'));
    await tester.see(rider, rider.text('نُسخ رابط الدعوة'));
    await answered(tester, rider, 'GET', '/referral');
  }, skip: skip != null, timeout: long);

  testWidgets('a captain asks for trips on the way home, then for all trips again', (tester) async {
    await reopen(tester, c: 53);
    await tester.captainGoesOnline(captain);
    await reopen(tester, c: 29);
    await tester.touch(captain, 'homeward-place');
    await tester.see(captain, captain.key('change-value'));
    await tester.enterText(captain.key('change-value'), 'باب اليمن');
    await tester.touch(captain, 'change-next');
    await tester.touchOn(captain, captain.containing('باب اليمن، صنعاء'));
    await tester.touch(captain, 'captain-29-fig-32:2764');
    await tester.seeScreen(captain, 1);
    // A newly opened app learns it from the server.
    await reopen(tester, c: 29);
    await tester.see(captain, captain.text('إيقاف وضع العودة'));
    await tester.touch(captain, 'captain-29-fig-32:2764');
    await tester.see(captain, captain.text('تفعيل وضع العودة'));
  }, skip: skip != null, timeout: long);

  testWidgets('a running trip is shared, and staff can call both people', (tester) async {
    await reopen(tester, r: 2, c: 1);
    await tester.riderBooks(rider);
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await tester.seeScreen(rider, 33);
    await tester.touch(rider, 'safety-reach');
    await tester.touchOn(rider, rider.text('مشاركة الرحلة'));
    await tester.seeScreen(rider, 57);
    await tester.touch(rider, 'rider-57-local-1-None-20-754');
    await tester.touchOn(rider, rider.text('نسخ الرابط'));
    await tester.see(rider, rider.containing('نُسخ الرابط'));

    await reopen(tester, o: 3);
    await tester.touch(control, 'control-03-fig-19:2208');
    await tester.seeScreen(control, 4);
    await tester.touch(control, 'control-04-fig-19:2218');
    await tester.seeScreen(control, 40);
    for (final (i, person) in ['الراكب $riderName', 'الكابتن $captainName'].indexed) {
      await tester.touch(control, 'control-40-fig-19:2222');
      await tester.touchOn(control, control.text(person));
      await tester.until(() => control.dialled.length == i + 1, 'the call to $person', on: control);
    }
    expect(control.dialled.toSet(), hasLength(2));

    await tester.touch(rider, 'rider-33-fig-32:2622');
    await tester.seeScreen(rider, 38);
    await tester.touch(rider, 'design-field-cancellation-reason');
    await tester.touchOn(rider, rider.text('تغيّرت خطتي'));
    await tester.see(rider, rider.text('0.00 ر.ي'));
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeScreen(rider, 50);
  }, skip: skip != null, timeout: long);

  testWidgets('staff filter trips and captains, and export a report', (tester) async {
    // The choices are longer than the sheet that shows them.
    Future<void> pick(String choice) async {
      await tester.touch(control, 'control-filter-status');
      await tester.see(control, control.text('الكل'));
      for (var i = 0; i < 4 && control.text(choice).evaluate().isEmpty; i++) {
        await tester.drag(control.type(ListView).last, const Offset(0, -150));
        await tester.pump(const Duration(milliseconds: 300));
      }
      await tester.touchOn(control, control.text(choice));
    }

    await reopen(tester, o: 3);
    await tester.touch(control, 'control-03-fig-32:2816');
    await tester.seeScreen(control, 62);
    await pick('ملغاة');
    await tester.touch(control, 'control-62-fig-32:2928');
    await tester.seeScreen(control, 3);
    await tester.see(control, control.containing('ملغاة'));
    await tester.settled([control]);
    expect(control.containing('مكتملة').evaluate(), isEmpty);

    for (final (state, listed) in [('موقوف', false), ('معتمد', true)]) {
      await reopen(tester, o: 6);
      await tester.touch(control, 'control-06-fig-32:2818');
      await tester.seeScreen(control, 65);
      await pick(state);
      await tester.touch(control, 'control-65-fig-32:2934');
      await tester.seeScreen(control, 67);
      await tester.settled([control]);
      expect(control.text(captainName).evaluate(), listed ? isNotEmpty : isEmpty, reason: control.shown);
    }

    await reopen(tester, o: 36);
    await tester.touch(control, 'control-36-report-format');
    await tester.touchOn(control, control.containing('ملف PDF'));
    await tester.touch(control, 'control-36-fig-32:2886');
    await tester.until(() => control.saved.isNotEmpty, 'the report file', on: control, within: const Duration(seconds: 60));
    expect(control.saved.single.name, endsWith('.pdf'));
    expect(control.saved.single.size, greaterThan(1000));
  }, skip: skip != null, timeout: long);

  testWidgets('the owner changes the sign-in limit and proposes a zone and a category', (tester) async {
    await reopen(tester, o: 66);
    await tester.until(() => control.seen.any((e) => e.method == 'GET' && e.path.contains('security') && e.status == 200), 'the policy', on: control);
    await tester.touch(control, 'security-attempts');
    await tester.touchOn(control, control.text('9'));
    await tester.touch(control, 'control-66-fig-32:2936');
    await tester.touch(control, 'change-save');
    await tester.seeScreen(control, 49);
    await reopen(tester, o: 66);
    await tester.see(control, control.text('9'));

    await reopen(tester, o: 12);
    await tester.until(() => control.seen.any((e) => e.method == 'GET' && e.path.endsWith('/zones') && e.status == 200), 'the zones', on: control);
    await tester.settled([control]);
    await tester.touch(control, 'control-12-fig-19:2270');
    await tester.seeScreen(control, 37);
    await tester.write(control, 'zone-name', 'منطقة المطار');
    if (control.text('اختر المدينة').evaluate().isNotEmpty) {
      await tester.touch(control, 'zone-city');
      await tester.touchOn(control, control.text('صنعاء'));
    }
    await tester.touch(control, 'control-37-fig-32:2888');
    await tester.see(control, control.key('change-value'));
    await tester.enterText(control.key('change-value'), '15.60, 44.30\n15.60, 44.34\n15.64, 44.34\n15.64, 44.30');
    await tester.touch(control, 'change-next');
    await tester.touch(control, 'change-send');
    await tester.see(control, control.containing('أُرسل الاقتراح'));

    await reopen(tester, o: 11);
    await tester.see(control, control.text('عائلي'));
    await tester.touch(control, 'control-11-fig-32:2836');
    await tester.seeScreen(control, 59);
    await tester.write(control, 'category-name', 'عائلي كبير');
    await tester.touch(control, 'control-59-fig-32:2922');
    await tester.touch(control, 'change-send');
    await tester.see(control, control.containing('أُرسل التعديل'));
    // It waits for another manager: riders still see the old name.
    await reopen(tester, o: 11);
    await tester.see(control, control.text('عائلي'));
  }, skip: skip != null, timeout: long);

  testWidgets('staff refuse a paper with a reason and the captain sees it', (tester) async {
    final other = Phone('captain');
    await tester.show([other]);
    await tester.captainJoins(other, name: 'كابتن ينتظر');
    await reopen(tester, o: 6);
    await tester.touch(control, 'control-06-fig-32:2822');
    await tester.see(control, control.text('كابتن ينتظر'));
    await tester.touch(control, 'control-68-fig-32:2948');
    await tester.seeScreen(control, 8);
    await tester.touch(control, 'control-08-document-0');
    await tester.see(control, control.key('document-file-viewer'));
    await tester.touchOn(control, control.text('إغلاق'));
    await tester.touch(control, 'control-08-fig-32:2826');
    await tester.seeScreen(control, 57);
    // Nothing is refused without a reason.
    await tester.touch(control, 'control-57-fig-32:2918');
    await tester.see(control, control.text('اختر سبب الرفض'));
    await tester.touch(control, 'design-field-document-reason');
    await tester.touchOn(control, control.text('الصورة غير واضحة'));
    await tester.write(control, 'control-document-instructions', 'أعد التصوير في ضوء النهار');
    await tester.touch(control, 'control-57-fig-32:2918');
    await tester.seeScreen(control, 49);
    final again = Phone('captain', again: other);
    await tester.show([again], screens: {again: 16});
    other.dispose();
    await tester.see(again, again.containing('مرفوض'));
    await tester.pumpWidget(const SizedBox());
    again.dispose();
  }, skip: skip != null, timeout: long);
}
