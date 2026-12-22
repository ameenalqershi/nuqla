import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';

/// The choices around a trip that the other live tests leave out: searching again, another category,
/// a discount code, a rider who never comes, and staff moving a trip to another captain.
/// Each test continues where the one before it stopped.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, control = Phone.none, second = Phone.none;
  const riderName = 'راكب الخيارات', captainName = 'كابتن عائلي', secondName = 'كابتن ثان';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 12));

  /// Closes the apps and opens them again, on any screen. The second captain only when asked.
  Future<void> reopen(WidgetTester tester, {int? r, int? c, int? o, int? s}) async {
    final old = [rider, captain, control, if (s != null) second];
    rider = Phone('rider', again: rider);
    captain = Phone('captain', again: captain);
    control = Phone('control', again: control);
    if (s != null) second = Phone('captain', again: second);
    await tester.show([rider, captain, control, if (s != null) second], screens: {rider: ?r, captain: ?c, control: ?o, second: ?s});
    for (final p in old) {
      p.dispose();
    }
  }

  Future<void> answered(WidgetTester tester, Phone phone, String method, String part) => tester.until(
    () => phone.seen.any((e) => e.method == method && e.path.contains(part) && e.status < 300), '$method $part', on: phone);

  /// Screens 2, 29 and 20: the rider names the destination and confirms where the phone stands.
  Future<void> ask(WidgetTester tester, {String to = 'باب اليمن'}) async {
    await tester.touch(rider, 'rider-02-fig-19:1982');
    await tester.write(rider, 'query', to);
    await tester.touch(rider, 'design-search-submit');
    await tester.see(rider, rider.containing('$to، صنعاء'));
    await tester.touch(rider, 'rider-29-fig-19:2046');
    await tester.seeScreen(rider, 20);
    await tester.see(rider, rider.containing('الزبيري'));
    await tester.touch(rider, 'rider-20-fig-19:2038');
  }

  /// From whichever category page the app opened, to the one asked for.
  Future<void> category(WidgetTester tester, int wanted) async {
    const moves = {
      4: {5: 'rider-04-fig-19:2052', 6: 'rider-04-fig-19:2054'},
      5: {4: 'rider-05-fig-19:2060', 6: 'rider-05-fig-19:2062'},
      6: {4: 'rider-06-fig-19:2068', 5: 'rider-06-fig-19:2070'},
    };
    await tester.until(() => [4, 5, 6].any((n) => rider.screen(n).evaluate().isNotEmpty), 'a category page', on: rider);
    final open = [4, 5, 6].firstWhere((n) => rider.screen(n).evaluate().isNotEmpty);
    if (open != wanted) await tester.touch(rider, moves[open]![wanted]!);
    await tester.seeScreen(rider, wanted);
  }

  /// The confirm button of screen 4, 5 or 6, in cash; a new rider is asked for a name first.
  Future<void> book(WidgetTester tester, int screen, String confirm, {String? newName}) async {
    await tester.touch(rider, confirm);
    await tester.seeScreen(rider, 22);
    await tester.touch(rider, 'rider-22-local-4-None-20-754');
    await tester.seeScreen(rider, screen);
    await tester.touch(rider, confirm);
    if (newName != null) {
      await tester.see(rider, rider.text('ما اسمك؟'));
      await tester.enterText(rider.key('change-value'), newName);
      await tester.touch(rider, 'change-next');
    }
    await tester.seeScreen(rider, 32);
  }

  /// Staff cancel a trip that is still searching, on screens 3, 4 and 40.
  Future<void> staffCancel(WidgetTester tester) async {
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
  }

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, captain, control, second) = (Phone('rider'), Phone('captain'), Phone('control'), Phone('captain'));
    }
  });

  testWidgets('with no car near, the rider searches again once a captain is online', (tester) async {
    await tester.show([rider, captain, control]);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName, category: 'عائلي');
    await tester.ownerSignsIn(control);
    await tester.ownerApproves(control, captainName);

    await reopen(tester, r: 2, c: 53);
    await ask(tester);
    await tester.seeScreen(rider, 42);
    expect(rider.screen(4).evaluate(), isEmpty);
    // The rider stays on the page while the captain comes online.
    await tester.captainGoesOnline(captain);
    await tester.touch(rider, 'rider-42-fig-32:2566');
    // Only the family car is near, so the app opens on its category.
    await tester.seeScreen(rider, 6);
    expect(rider.seen.where((e) => e.path.endsWith('/fare-quotes/options') && e.status == 200), isNotEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('a taxi goes to the taxi, and the family car is never offered it', (tester) async {
    final taxi = Phone('captain');
    await tester.show([taxi]);
    await tester.captainJoins(taxi, name: 'كابتن تاكسي', category: 'تاكسي');
    await reopen(tester, o: 1);
    await tester.ownerApproves(control, 'كابتن تاكسي');
    var cab = Phone('captain', again: taxi);
    await tester.show([cab], screens: {cab: 53});
    taxi.dispose();
    await tester.captainGoesOnline(cab);
    final online = cab;
    cab = Phone('captain', again: online);
    rider = Phone('rider', again: rider);
    captain = Phone('captain', again: captain);
    await tester.show([rider, captain, cab], screens: {rider: 2, captain: 1, cab: 1});
    online.dispose();

    await ask(tester);
    await category(tester, 5);
    await book(tester, 5, 'rider-05-fig-19:2066', newName: riderName);
    await tester.seeScreen(cab, 2);
    expect(captain.screen(2).evaluate(), isEmpty, reason: 'a taxi trip was offered to a family car');
    await tester.touch(cab, 'captain-02-fig-19:2128');
    await tester.seeScreen(cab, 3);
    await tester.seeScreen(rider, 33);
    expect(captain.screen(2).evaluate(), isEmpty);

    // A newly opened control app reads the category the server kept.
    await reopen(tester, o: 3);
    await tester.touch(control, 'control-03-fig-19:2208');
    await tester.seeScreen(control, 4);
    await tester.see(control, control.containing('تاكسي'));
    await staffCancel(tester);
    await tester.pumpWidget(const SizedBox());
    cab.dispose();
  }, skip: skip != null, timeout: long);

  testWidgets('a family trip reaches the family car, and the captain reports the rider who never came', (tester) async {
    await reopen(tester, r: 2, c: 1);
    await ask(tester);
    await category(tester, 6);
    await book(tester, 6, 'rider-06-fig-19:2074');
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await tester.seeScreen(captain, 3);
    await tester.seeScreen(rider, 33);
    await tester.touch(captain, 'captain-03-fig-19:2132');
    await tester.seeScreen(captain, 4);

    // The captain may report the rider only after waiting at the pickup as long as the policy says.
    await tester.passes(const Duration(seconds: 305));
    await tester.touch(captain, 'captain-04-fig-32:2698');
    await tester.seeScreen(captain, 31);
    await tester.touch(captain, 'captain-31-fig-32:2700');
    await answered(tester, captain, 'POST', '/actions');
    await tester.until(() => captain.screen(31).evaluate().isEmpty && captain.screen(4).evaluate().isEmpty,
        'the captain to leave the trip', on: captain);

    // Read back by newly opened apps.
    await reopen(tester, r: 26, o: 3);
    await tester.see(rider, rider.containing('بلاغ عدم حضور'));
    await tester.touch(control, 'control-03-fig-19:2208');
    await tester.seeScreen(control, 4);
    await tester.see(control, control.containing('عائلي'));
  }, skip: skip != null, timeout: Timeout(Duration(minutes: 15)));

  testWidgets('a code typed on screen 19 is checked by the server, and a wrong one is refused', (tester) async {
    await reopen(tester, o: 18);
    await tester.touch(control, 'control-18-fig-19:2316');
    await tester.seeScreen(control, 32);
    await tester.write(control, 'promo-code', 'choice');
    await tester.touch(control, 'promo-kind');
    await tester.touchOn(control, control.containing('مبلغ ثابت').last);
    await tester.write(control, 'promo-value', '300');
    await tester.touch(control, 'promo-end');
    await tester.pump(const Duration(milliseconds: 400));
    await tester.tap(find.text('OK').evaluate().isEmpty ? find.byType(TextButton).last : find.text('OK'));
    await tester.pump(const Duration(milliseconds: 400));
    await tester.touch(control, 'control-32-fig-32:2882');
    // The offer goes to the one city the server lists for this desk, and the confirmation names it.
    await tester.see(control, control.text('يسري في صنعاء فقط'));
    await tester.touch(control, 'change-publish');
    await tester.seeScreen(control, 18);

    await reopen(tester, r: 27);
    await tester.touch(rider, 'rider-27-fig-19:2104');
    await tester.seeScreen(rider, 19);
    await tester.write(rider, 'promo-code', 'wrong');
    await tester.touch(rider, 'rider-19-fig-19:2110');
    await tester.seeRefused(rider, 'رمز الخصم غير صحيح');
    expect(rider.screen(19).evaluate(), isNotEmpty);
    await tester.write(rider, 'promo-code', ' choice ');
    await tester.touch(rider, 'rider-19-fig-19:2110');
    await tester.seeScreen(rider, 27);
    await tester.see(rider, rider.containing('مُطبّق على رحلتك القادمة'));
    expect(rider.seen.where((e) => e.method == 'POST' && e.path.contains('coupon') && e.status < 300), isNotEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('staff move an accepted trip to another captain, who takes it', (tester) async {
    await tester.show([second]);
    await tester.captainJoins(second, name: secondName, category: 'عائلي');
    await reopen(tester, o: 1, s: 1);
    await tester.ownerApproves(control, secondName);
    await reopen(tester, r: 2, c: 1, s: 53);
    await tester.captainGoesOnline(second);

    await ask(tester);
    await category(tester, 6);
    await book(tester, 6, 'rider-06-fig-19:2074');
    await tester.until(() => captain.screen(2).evaluate().isNotEmpty || second.screen(2).evaluate().isNotEmpty, 'an offer', on: rider);
    final (first, otherName) = captain.screen(2).evaluate().isNotEmpty
        ? (captain, secondName) : (second, captainName);
    await tester.touch(first, 'captain-02-fig-19:2128');
    await tester.seeScreen(first, 3);
    await tester.seeScreen(rider, 33);

    // Either captain may have been asked first, so both wait where an offer arrives.
    await reopen(tester, c: 1, o: 3, s: 1);
    await tester.touch(control, 'control-03-fig-19:2208');
    await tester.seeScreen(control, 4);
    await tester.touch(control, 'control-04-fig-19:2218');
    await tester.seeScreen(control, 40);
    await tester.touch(control, 'control-40-fig-19:2220');
    await tester.seeScreen(control, 5);
    await tester.see(control, control.text(otherName));
    // Nothing is sent before a captain and a reason are chosen.
    expect(control.key('control-05-fig-19:2228').evaluate(), isEmpty);
    // The captain on the trip is not offered again: the other one is the only row.
    expect(control.key('control-05-candidate-1').evaluate(), isEmpty);
    await tester.touch(control, 'control-05-candidate-0');
    await tester.touch(control, 'design-field-reassign-reason');
    await tester.touchOn(control, control.text('الكابتن غير متاح'));
    await tester.touch(control, 'control-05-fig-19:2228');
    await tester.seeScreen(control, 3);
    await answered(tester, control, 'POST', '/reassign');

    // The chosen captain receives it, and a newly opened rider app shows who is coming.
    final chosen = otherName == secondName ? second : captain;
    await tester.seeScreen(chosen, 2);
    await tester.touch(chosen, 'captain-02-fig-19:2128');
    await tester.seeScreen(chosen, 3);
    // The rider's open trip page changes to the new captain by itself.
    await tester.seeScreen(rider, 33);
    await tester.see(rider, rider.text(otherName));
    // A newly opened rider app returns to the trip, with the new captain.
    await reopen(tester, r: 2, s: 1);
    await tester.seeScreen(rider, 33, within: const Duration(seconds: 40));
    await tester.see(rider, rider.text(otherName));
  }, skip: skip != null, timeout: long);

  testWidgets('a captain reports a problem with a photo, then answers with another one', (tester) async {
    Future<void> describe(String text) async {
      await tester.touch(captain, 'support-message');
      await tester.see(captain, captain.key('support-message-text'));
      await tester.enterText(captain.key('support-message-text'), text);
      await tester.touch(captain, 'support-message-save');
    }

    Future<void> photo() async {
      await tester.touch(captain, 'support-image');
      await tester.touch(captain, 'document-image-gallery');
    }

    await reopen(tester, c: 17);
    await tester.touch(captain, 'captain-17-fig-19:2184');
    await tester.seeScreen(captain, 27);
    await tester.touch(captain, 'support-category');
    await tester.touchOn(captain, captain.text('مشكلة في الدفع'));
    await describe('لم تصل التسوية');
    await photo();
    await tester.touch(captain, 'captain-27-fig-19:2198');
    await tester.seeScreen(captain, 35, within: const Duration(seconds: 60));
    await tester.see(captain, captain.text('بانتظار رد الدعم'));
    await tester.touch(captain, 'captain-35-fig-32:2722');
    await tester.seeScreen(captain, 46);
    await describe('هل من جديد؟');
    await photo();
    await tester.touch(captain, 'captain-46-fig-32:2754');
    await tester.seeScreen(captain, 35, within: const Duration(seconds: 60));
    expect(captain.seen.where((e) => e.method == 'POST' && e.path.endsWith('/complete') && e.status < 300), hasLength(2));

    // A newly opened app reads both messages from the server, and staff see the ticket.
    await reopen(tester, c: 17, o: 19);
    await tester.touch(captain, 'captain-17-fig-19:2186');
    await tester.seeScreen(captain, 35);
    await tester.touch(captain, 'support-conversation');
    await tester.see(captain, captain.containing('هل من جديد؟'));
    expect(captain.containing('لم تصل التسوية').evaluate(), isNotEmpty);
    await tester.see(control, control.containing('مشكلة في الدفع'));
  }, skip: skip != null, timeout: long);
}
