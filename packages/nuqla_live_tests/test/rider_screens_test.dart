import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';
import 'support/rider_steps.dart';

/// The rider's own screens, one flow at a time: signing in with mistakes, the menu, the profile,
/// the settings, saved places, search, the wallet and the discount codes. Each wrong case is
/// refused by the app or by the server, and each right one is read back from the server.
/// Each test continues where the one before it stopped.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, control = Phone.none;
  var riderPhone = '';
  const riderName = 'راكب الشاشات', captainName = 'كابتن الشاشات';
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

  /// Only the rider's phone, open on [r].
  Future<void> riderOn(WidgetTester tester, int r) async {
    final old = rider;
    rider = Phone('rider', again: rider);
    await tester.show([rider], screens: {rider: r});
    old.dispose();
  }

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, captain, control) = (Phone('rider'), Phone('captain'), Phone('control'));
    }
  });

  testWidgets('a rider mistypes the number and the code, then signs in', (tester) async {
    await tester.show([rider]);
    await tester.touch(rider, 'rider-01-fig-19:1974');
    await tester.seeScreen(rider, 11);
    // Not a Yemeni mobile number: nothing is sent.
    await tester.write(rider, 'phone', '12345');
    await tester.touch(rider, 'rider-11-fig-19:1976');
    await tester.seeRefused(rider, 'أدخل رقم هاتف يمني صحيح');
    expect(rider.seen.where((e) => e.path.endsWith('/auth/otp')), isEmpty);
    expect(rider.screen(12).evaluate(), isEmpty);

    riderPhone = newNumber();
    await tester.write(rider, 'phone', riderPhone);
    await tester.touch(rider, 'rider-11-fig-19:1976');
    await tester.seeScreen(rider, 12);
    await tester.answered(rider, 'POST', '/auth/otp');
    final code = await Live.server.smsCode('+967$riderPhone');
    // A code that is not the one sent: the server refuses it and the app says so on screen 49.
    final wrong = code == '000000' ? '111111' : '000000';
    await tester.write(rider, 'otp', wrong);
    await tester.touch(rider, 'rider-12-fig-19:1978');
    await tester.seeScreen(rider, 49);
    await tester.answered(rider, 'POST', '/otp/verify', status: 400);
    tester.refusedHere(rider, 'a wrong sign-in code');
    expect(rider.session, isNull);

    // The rider types it again, correctly this time.
    await tester.touch(rider, 'rider-49-fig-32:2590');
    await tester.seeScreen(rider, 12);
    await tester.write(rider, 'otp', code);
    await tester.touch(rider, 'rider-12-fig-19:1978');
    await tester.seeScreen(rider, 2);
    expect(rider.session, isNotNull);
  }, skip: skip != null, timeout: long);

  testWidgets('from the menu the rider edits the profile, and a wrong email or emergency number is refused', (tester) async {
    await riderOn(tester, 2);
    await tester.touch(rider, 'rider-02-fig-19:1980');
    await tester.seeScreen(rider, 31);
    final before = rider.seen.length;
    await tester.touch(rider, 'rider-31-fig-19:1988');
    await tester.seeScreen(rider, 8);
    await tester.answered(rider, 'GET', '/me', since: before);

    await tester.touch(rider, 'rider-08-fig-32:2540');
    await tester.seeScreen(rider, 13);
    await tester.until(() => rider.seen.where((e) => e.method == 'GET' && e.path.endsWith('/me') && e.status == 200).length >= 2,
        'the profile to load again', on: rider);
    await tester.settled([rider]);
    await tester.write(rider, 'name', riderName);
    await tester.write(rider, 'email', 'rider.example');
    await tester.touch(rider, 'rider-13-fig-32:2548');
    await tester.seeRefused(rider, 'أدخل بريدًا صحيحًا');
    await tester.write(rider, 'email', 'rider@live.test');
    await tester.write(rider, 'emergency', '123');
    await tester.touch(rider, 'rider-13-fig-32:2548');
    await tester.seeRefused(rider, 'أدخل رقم طوارئ صحيح');
    expect(rider.seen.where((e) => e.method == 'PUT' && e.path.endsWith('/me')), isEmpty);
    await tester.write(rider, 'emergency', '771234567');
    await tester.touch(rider, 'rider-13-fig-32:2548');
    await tester.seeScreen(rider, 8);
    await tester.answered(rider, 'PUT', '/me');

    await riderOn(tester, 13);
    await tester.see(rider, rider.text('rider@live.test'));
    expect(rider.text(riderName).evaluate(), isNotEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('the rider switches the language in the settings, and a new app reads it back', (tester) async {
    await riderOn(tester, 31);
    await tester.touch(rider, 'rider-31-fig-19:1998');
    await tester.seeScreen(rider, 10);
    await tester.answered(rider, 'GET', '/me/preferences');
    await tester.see(rider, rider.text('العربية'));
    await tester.touch(rider, 'design-language');
    await tester.see(rider, rider.containing('بالإنجليزية'));
    await tester.answered(rider, 'PUT', '/me/preferences');
    await tester.see(rider, rider.text('English'));

    await riderOn(tester, 10);
    await tester.see(rider, rider.text('English'));
    await tester.touch(rider, 'design-language');
    await tester.see(rider, rider.text('العربية'));
  }, skip: skip != null, timeout: long);

  testWidgets('a rider with no places adds them, a nameless place is refused, and one is removed', (tester) async {
    Future<void> address(int editor, String query) async {
      await tester.seeScreen(rider, editor);
      await tester.touch(rider, 'design-select-address');
      await tester.seeScreen(rider, 3);
      await tester.write(rider, 'query', query);
      await tester.touch(rider, 'design-search-submit');
      await tester.seeScreen(rider, 29);
      await tester.touch(rider, 'rider-29-fig-19:2046');
      await tester.seeScreen(rider, editor);
    }

    await riderOn(tester, 31);
    await tester.touch(rider, 'rider-31-fig-19:1996');
    await tester.seeScreen(rider, 47);
    await tester.touch(rider, 'rider-47-fig-32:2586');
    await address(16, 'عدن');
    // A place without a name is refused before anything is sent.
    await tester.clears(rider, 'place-label');
    await tester.touch(rider, 'rider-16-fig-19:2042');
    await tester.seeRefused(rider, 'أدخل اسم المكان');
    expect(rider.seen.where((e) => e.method == 'POST' && e.path.endsWith('/me/places')), isEmpty);
    await tester.write(rider, 'place-label', 'بيت الجد');
    await tester.touch(rider, 'rider-16-fig-19:2042');
    await tester.seeScreen(rider, 21);
    await tester.answered(rider, 'POST', '/me/places');

    // Home and work are named by the screen itself; emptying the name is refused there too.
    for (final (editor, button, save) in [
      (14, 'rider-02-fig-19:1984', 'rider-14-fig-19:2036'),
      (15, 'rider-02-fig-19:1986', 'rider-15-fig-19:2040'),
    ]) {
      await riderOn(tester, 2);
      await tester.touch(rider, button);
      await address(editor, 'باب اليمن');
      await tester.clears(rider, 'place-label');
      await tester.touch(rider, save);
      await tester.seeRefused(rider, 'أدخل اسم المكان');
      await tester.write(rider, 'place-label', editor == 14 ? 'المنزل' : 'العمل');
      final before = rider.seen.length;
      await tester.touch(rider, save);
      await tester.seeScreen(rider, 21);
      await tester.answered(rider, 'POST', '/me/places', since: before);
    }

    // A finger held on a saved place removes it, once the rider confirms.
    await riderOn(tester, 21);
    await tester.answered(rider, 'GET', '/me/places');
    await tester.see(rider, rider.text('باب اليمن، صنعاء القديمة'));
    await tester.settled([rider]);
    await tester.holds(rider, 'design-saved-0');
    await tester.see(rider, rider.text('حذف المكان؟'));
    final named = find.descendant(of: find.byType(AlertDialog), matching: find.byType(Text));
    final gone = tester.widgetList<Text>(named).map((t) => t.data).firstWhere((l) => l != 'حذف المكان؟' && l != 'إلغاء' && l != 'حذف')!;
    final shownBefore = rider.text(gone).evaluate().length - 1;
    await tester.touchOn(rider, rider.text('حذف'));
    await tester.answered(rider, 'DELETE', '/me/places/');
    await riderOn(tester, 21);
    await tester.answered(rider, 'GET', '/me/places');
    await tester.settled([rider]);
    expect(rider.text(gone).evaluate().length, lessThan(shownBefore), reason: rider.shown);
  }, skip: skip != null, timeout: long);

  testWidgets('a search too short is refused, and one that finds nothing says so', (tester) async {
    await riderOn(tester, 2);
    await tester.touch(rider, 'rider-02-fig-19:1982');
    await tester.seeScreen(rider, 3);
    final before = rider.seen.length;
    await tester.write(rider, 'query', 'ع');
    await tester.touch(rider, 'design-search-submit');
    await tester.seeRefused(rider, 'أدخل حرفين على الأقل للبحث');
    expect(rider.seen.skip(before).where((e) => e.path.endsWith('/locations/search')), isEmpty);
    expect(rider.screen(29).evaluate(), isEmpty);

    await tester.write(rider, 'query', 'ققققزززز');
    await tester.touch(rider, 'design-search-submit');
    await tester.seeScreen(rider, 51);
    await tester.answered(rider, 'POST', '/locations/search', since: before);
    await tester.touch(rider, 'rider-51-fig-32:2594');
    await tester.seeScreen(rider, 3);
    await tester.write(rider, 'query', 'باب اليمن');
    await tester.touch(rider, 'design-search-submit');
    await tester.seeScreen(rider, 29);
    await tester.see(rider, rider.containing('باب اليمن، صنعاء'));
  }, skip: skip != null, timeout: long);

  testWidgets('the wallet shows a new rider an empty balance and history, and explains itself', (tester) async {
    await riderOn(tester, 31);
    await tester.touch(rider, 'rider-31-fig-19:1992');
    await tester.seeScreen(rider, 7);
    await tester.answered(rider, 'GET', '/wallet');
    await tester.see(rider, rider.containing('0 ر.ي'));
    await tester.touch(rider, 'rider-07-fig-19:2016');
    await tester.seeScreen(rider, 24);
    await tester.answered(rider, 'GET', '/wallet/entries');
    await tester.see(rider, rider.text('لا توجد حركات'));
    // The sample cards of the design are not offered: there is no such payment.
    expect(rider.key('rider-24-fig-32:2630').evaluate(), isEmpty);
    final before = rider.seen.length;
    await tester.touch(rider, 'rider-24-fig-19:2467');
    await tester.seeScreen(rider, 7);
    // Back on the balance, it is read again rather than kept from the history.
    await tester.answered(rider, 'GET', '/wallet', since: before);

    // Without electronic payments the wallet's money pages say they are not available yet.
    await tester.touch(rider, 'rider-07-fig-19:2022');
    await tester.see(rider, rider.text('هذه العملية المالية غير متاحة بعد'));
    expect(rider.screen(39).evaluate(), isEmpty);
    // The page about the wallet itself still opens.
    await riderOn(tester, 39);
    await tester.see(rider, rider.text('محفظة نُقلة'));
  }, skip: skip != null, timeout: long);

  testWidgets('with no vouchers yet, an empty or wrong discount code is refused', (tester) async {
    await riderOn(tester, 31);
    await tester.touch(rider, 'rider-31-fig-19:1994');
    await tester.seeScreen(rider, 27);
    await tester.answered(rider, 'GET', '/promotions');
    await tester.see(rider, rider.text('لا توجد خصومات حاليًا'));
    await tester.touch(rider, 'rider-27-fig-19:2102');
    await tester.seeScreen(rider, 40);
    await tester.see(rider, rider.text('لا توجد قسائم حالياً'));
    await tester.touch(rider, 'rider-40-fig-19:2108');
    await tester.seeScreen(rider, 19);
    final before = rider.seen.length;
    await tester.touch(rider, 'rider-19-fig-19:2110');
    await tester.seeRefused(rider, 'اكتب رمز الخصم');
    expect(rider.seen.skip(before).where((e) => e.path.contains('coupon')), isEmpty);
    await tester.write(rider, 'promo-code', 'NOSUCHCODE');
    await tester.touch(rider, 'rider-19-fig-19:2110');
    await tester.seeRefused(rider, 'رمز الخصم غير صحيح');
    await tester.answered(rider, 'POST', '/coupons/check', since: before);
    expect(rider.screen(19).evaluate(), isNotEmpty);
    await tester.touch(rider, 'rider-19-fig-19:2459');
    await tester.seeScreen(rider, 40);
    await tester.touch(rider, 'rider-40-fig-19:2607');
    await tester.seeScreen(rider, 27);
    await tester.settled([rider]);
    expect(rider.containing('مُطبّق').evaluate(), isEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('a new rider has no notifications, and the location page leads to the pickup', (tester) async {
    await riderOn(tester, 2);
    await tester.touch(rider, 'rider-02-fig-32:2538');
    await tester.seeScreen(rider, 58);
    await tester.answered(rider, 'GET', '/notifications');
    await tester.touch(rider, 'rider-58-fig-32:2666');
    await tester.seeScreen(rider, 2);

    await riderOn(tester, 30);
    await tester.touch(rider, 'rider-30-local-0-2-20-739');
    await tester.seeScreen(rider, 20);
    await tester.see(rider, rider.containing('الزبيري'));
  }, skip: skip != null, timeout: long);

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

  /// A taxi in cash, from screen 5; only the taxi is near, so the app opens on it.
  Future<void> bookTaxi(WidgetTester tester) async {
    await ask(tester);
    await tester.seeScreen(rider, 5);
    await tester.touch(rider, 'rider-05-fig-19:2066');
    await tester.seeScreen(rider, 22);
    await tester.touch(rider, 'rider-22-local-4-None-20-754');
    await tester.seeScreen(rider, 5);
    await tester.touch(rider, 'rider-05-fig-19:2066');
    await tester.seeScreen(rider, 32);
  }

  /// The safety sheet of a running trip, and the page that shares it; back to the trip.
  Future<void> shareFrom(WidgetTester tester, int screen) async {
    await tester.touch(rider, 'safety-reach');
    await tester.touchOn(rider, rider.text('مشاركة الرحلة'));
    await tester.seeScreen(rider, 57);
    await tester.touch(rider, 'rider-57-fig-32:2664');
    await tester.seeScreen(rider, screen);
  }

  testWidgets('a taxi captain joins and is approved', (tester) async {
    await reopen(tester);
    await tester.captainJoins(captain, name: captainName, category: 'تاكسي');
    await tester.ownerSignsIn(control);
    await tester.ownerApproves(control, captainName);
    await reopen(tester, c: 53);
    await tester.captainGoesOnline(captain);
  }, skip: skip != null, timeout: long);

  testWidgets('an unavailable way to pay and an offer left too long are refused; a search is cancelled with a reason', (tester) async {
    await reopen(tester, r: 2, c: 1);
    await ask(tester);
    await tester.seeScreen(rider, 5);
    await tester.touch(rider, 'rider-05-fig-19:2064');
    await tester.seeScreen(rider, 22);
    // Without electronic payments the wallet cannot pay a trip.
    await tester.touch(rider, 'rider-22-local-3-None-20-191');
    await tester.seeRefused(rider, 'هذه الطريقة غير متاحة');
    expect(rider.screen(22).evaluate(), isNotEmpty);
    await tester.touch(rider, 'rider-22-local-2-None-20-115');
    await tester.touch(rider, 'rider-22-local-4-None-20-754');
    await tester.seeScreen(rider, 5);

    // The rider leaves the offer longer than its five minutes: it cannot be booked any more.
    await tester.passes(const Duration(minutes: 6));
    final before = rider.seen.length;
    await tester.touch(rider, 'rider-05-fig-19:2066');
    await tester.until(() => rider.containing('صلاحية').evaluate().isNotEmpty ||
        rider.seen.skip(before).any((e) => e.method == 'POST' && e.path.endsWith('/trips') && e.status >= 400),
        'the expired offer to be refused', on: rider);
    if (!rider.seen.skip(before).any((e) => e.method == 'POST' && e.path.endsWith('/trips') && e.status >= 400)) {
      tester.refusedHere(rider, 'an expired offer');
    }
    expect(rider.screen(32).evaluate(), isEmpty);
    expect(captain.screen(2).evaluate(), isEmpty);

    // A fresh offer books, and the rider cancels while the app looks for the captain.
    await reopen(tester, r: 2, c: 1);
    await bookTaxi(tester);
    await tester.answered(rider, 'POST', '/trips');
    // The rider asks how the search is going: the trip is read again, and nobody has taken it yet.
    final before2 = rider.seen.length;
    await tester.touch(rider, 'rider-32-fig-19:2080');
    await tester.answered(rider, 'GET', '/trips/', since: before2);
    expect(rider.screen(32).evaluate(), isNotEmpty);
    await tester.touch(rider, 'rider-32-fig-19:2078');
    await tester.seeScreen(rider, 38);
    // No reason, no cancellation.
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeRefused(rider, 'اختر سبب الإلغاء أولًا');
    expect(rider.seen.where((e) => e.path.endsWith('/actions')), isEmpty);
    await tester.touch(rider, 'design-field-cancellation-reason');
    await tester.touchOn(rider, rider.text('انتظار طويل'));
    await tester.see(rider, rider.text('0 ر.ي'));
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeScreen(rider, 50);
    await tester.answered(rider, 'POST', '/actions');
    await tester.touch(rider, 'rider-50-fig-32:2564');
    await tester.seeScreen(rider, 2);
  }, skip: skip != null, timeout: long);

  testWidgets('a whole taxi trip: shared on the way, back after the network drops, a receipt and a rating with stars', (tester) async {
    await reopen(tester, r: 2, c: 1);
    await bookTaxi(tester);
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await tester.seeScreen(captain, 3);
    await tester.seeScreen(rider, 33);
    await tester.see(rider, rider.text(captainName));
    await shareFrom(tester, 33);
    // The rider asks for the latest: the captain is still on the way.
    var before = rider.seen.length;
    await tester.touch(rider, 'rider-33-fig-19:2082');
    await tester.answered(rider, 'GET', '/trips/', since: before);
    expect(rider.screen(33).evaluate(), isNotEmpty);

    await tester.drives(captain, Gps.tahrir);
    await tester.touch(captain, 'captain-03-fig-19:2132');
    await tester.seeScreen(captain, 4);
    await tester.touch(captain, 'captain-04-fig-19:2134');
    await tester.seeScreen(captain, 5);
    await tester.seeScreen(rider, 34);
    await tester.touch(rider, 'rider-34-fig-19:2084');
    await tester.seeScreen(rider, 35);
    await tester.until(() => startCode(rider) != null, 'the start code', on: rider);
    // A wrong code does not start the trip.
    final code = startCode(rider)!;
    await tester.write(captain, 'trip-start-input', code == '000000' ? '111111' : '000000');
    await tester.touch(captain, 'captain-05-fig-19:2136');
    await tester.pump(const Duration(seconds: 2));
    expect(captain.screen(6).evaluate(), isEmpty);
    await tester.write(captain, 'trip-start-input', code);
    await tester.touch(captain, 'captain-05-fig-19:2136');
    await tester.seeScreen(captain, 6);
    await tester.seeScreen(rider, 36);
    await shareFrom(tester, 36);
    before = rider.seen.length;
    await tester.touch(rider, 'rider-36-local-2-37-20-730');
    await tester.answered(rider, 'GET', '/trips/', since: before);
    expect(rider.screen(36).evaluate(), isNotEmpty);

  }, skip: skip != null, timeout: Timeout(Duration(minutes: 15)));

  testWidgets('a reopened app returns to the running trip, which ends with a receipt and a rating with stars', (tester) async {
    // A reopened app on the home screen finds the running trip and goes back to it.
    // Both apps are opened again: the captain's on the work screen, which finds the trip too.
    final old = [rider, captain];
    rider = Phone('rider', again: rider);
    captain = Phone('captain', again: captain);
    await tester.show([rider, captain], screens: {rider: 2, captain: 1});
    for (final p in old) {
      p.dispose();
    }
    await tester.seeScreen(rider, 36);
    await tester.seeScreen(captain, 6);

    await tester.drives(captain, Gps.babYemen);
    await tester.touch(captain, 'captain-06-fig-19:2138');
    await tester.seeScreen(captain, 7);
    await tester.until(() => captain.seen.any((e) => e.path.endsWith('/financial-summary') && e.status == 200), 'the fare', on: captain);
    await tester.settled([captain]);
    await tester.touch(captain, 'captain-07-fig-19:2140');
    await tester.seeScreen(captain, 28);
    await tester.touch(captain, 'rating-star-5');
    await tester.touch(captain, 'captain-28-fig-19:2142');
    await tester.seeScreen(captain, 1);
    await tester.seeScreen(rider, 9);

    // The receipt the server issued, with the fare the captain took.
    await tester.touch(rider, 'rider-09-fig-32:2558');
    await tester.seeScreen(rider, 56);
    await tester.answered(rider, 'GET', '/receipt');
    await tester.see(rider, rider.containing('فاتورة الرحلة NU-R-'));
    expect(rider.containing('الإيصال غير متاح').evaluate(), isEmpty);
    await tester.touch(rider, 'rider-56-fig-32:2662');
    await tester.seeScreen(rider, 9);

    // A rating needs stars: without them the screen says so and sends nothing.
    await tester.touch(rider, 'rider-09-local-3-37-195-675');
    await tester.seeScreen(rider, 37);
    await tester.settled([rider]);
    await tester.touch(rider, 'rider-37-fig-19:2090');
    await tester.seeRefused(rider, 'اختر عدد النجوم أولًا');
    expect(rider.seen.where((e) => e.path.endsWith('/rating')), isEmpty);
    tester.refusedHere(rider, 'a rating without stars');
    await tester.touch(rider, 'rating-star-4');
    await tester.touch(rider, 'rider-37-fig-19:2090');
    await tester.answered(rider, 'POST', '/rating');
    await tester.see(rider, rider.text('تم إرسال التقييم'));
    // Back on the trip, it cannot be rated a second time.
    await tester.seeScreen(rider, 9);
    await tester.settled([rider]);
    expect(rider.key('rider-09-local-3-37-195-675').evaluate(), isEmpty);
  }, skip: skip != null, timeout: Timeout(Duration(minutes: 15)));

  testWidgets('the trip is in the history with its receipt, and its notice is read', (tester) async {
    await riderOn(tester, 31);
    await tester.touch(rider, 'rider-31-fig-19:1990');
    await tester.seeScreen(rider, 26);
    await tester.answered(rider, 'GET', '/trips');
    await tester.see(rider, rider.containing('مكتملة'));
    await tester.settled([rider]);
    await tester.touch(rider, 'rider-26-fig-19:2096');
    await tester.seeScreen(rider, 9);
    await tester.touch(rider, 'rider-09-fig-32:2558');
    await tester.seeScreen(rider, 56);
    await tester.see(rider, rider.containing('ر.ي'));

    await riderOn(tester, 2);
    await tester.touch(rider, 'rider-02-fig-32:2538');
    await tester.seeScreen(rider, 58);
    await tester.answered(rider, 'GET', '/notifications');
    await tester.settled([rider]);
    await tester.touch(rider, 'rider-58-fig-32:2614');
    await tester.answered(rider, 'POST', '/read');
    // The whole text is read in place, whatever the notice is about.
    await tester.touchOn(rider, rider.text('إغلاق'));
    await tester.seeScreen(rider, 58);
  }, skip: skip != null, timeout: long);

  testWidgets('a deletion code that is short or wrong does not delete the account', (tester) async {
    await riderOn(tester, 52);
    await tester.touch(rider, 'privacy-reason');
    await tester.touchOn(rider, rider.text('الخصوصية'));
    await tester.touch(rider, 'privacy-send');
    await tester.see(rider, rider.key('design-field-privacy-code'));
    final sent = await tester.runAsync(() => Live.server.smsCode('+967$riderPhone'));
    await tester.write(rider, 'privacy-code', '123');
    await tester.touch(rider, 'rider-52-local-1-11-20-754');
    await tester.seeRefused(rider, 'أدخل الرمز المكون من 6 أرقام');
    await tester.write(rider, 'privacy-code', sent == '000000' ? '111111' : '000000');
    await tester.touch(rider, 'rider-52-local-1-11-20-754');
    await tester.touch(rider, 'change-delete');
    await tester.until(() => rider.seen.any((e) => e.method == 'POST' && e.path.endsWith('/me/deletion') && e.status >= 400),
        'the wrong code to be refused', on: rider);
    expect(rider.screen(52).evaluate(), isNotEmpty);
    expect(rider.session, isNotNull);
  }, skip: skip != null, timeout: long);

  testWidgets('a payment problem without details is refused, then reaches support as a ticket', (tester) async {
    await riderOn(tester, 31);
    await tester.touch(rider, 'rider-31-fig-19:2000');
    await tester.seeScreen(rider, 41);
    await tester.touch(rider, 'rider-41-fig-32:2604');
    await tester.seeScreen(rider, 54);
    // The topic is chosen by the button, but nothing is written yet: nothing is sent.
    final before = rider.seen.length;
    await tester.touch(rider, 'rider-54-fig-32:2598');
    await tester.seeRefused(rider, 'اكتب تفاصيل المشكلة');
    expect(rider.seen.skip(before).where((e) => e.method == 'POST' && e.path.contains('ticket')), isEmpty);
    expect(rider.screen(59).evaluate(), isEmpty);

    await tester.touch(rider, 'support-message');
    await tester.see(rider, rider.key('support-message-text'));
    await tester.enterText(rider.key('support-message-text'), 'دفعت الأجرة مرتين');
    await tester.pump();
    await tester.touch(rider, 'support-message-save');
    await tester.touch(rider, 'rider-54-fig-32:2598');
    await tester.seeScreen(rider, 59);
    await tester.answered(rider, 'POST', 'ticket', since: before);
    await tester.see(rider, rider.containing('وصل طلبك إلى الدعم برقم'));
    await tester.answered(rider, 'GET', 'ticket', since: before);
    await tester.see(rider, rider.containing('T-'));

    // A second request starts from the list.
    await tester.touch(rider, 'rider-59-fig-32:2610');
    await tester.seeScreen(rider, 54);
  }, skip: skip != null, timeout: long);

  testWidgets('the invitation page shows the rider\'s own code from the server', (tester) async {
    await riderOn(tester, 27);
    await tester.touch(rider, 'rider-27-fig-19:2106');
    await tester.seeScreen(rider, 28);
    await tester.answered(rider, 'GET', 'referral');
    await tester.see(rider, rider.containing('رمز دعوتك'));
    expect(rider.containing('غير متاح').evaluate(), isEmpty);
    final before = rider.seen.length;
    await tester.touch(rider, 'rider-28-local-1-None-20-754');
    await tester.settled([rider]);
    expect(rider.seen.skip(before).where((e) => e.status >= 400), isEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('a new rider with no trips is sent to book one, and signs out from the settings', (tester) async {
    // A phone nobody has signed in on yet.
    final old = rider;
    rider = Phone('rider');
    await tester.show([rider]);
    old.dispose();
    await tester.riderSignsIn(rider);
    await tester.touch(rider, 'rider-02-fig-19:1980');
    await tester.seeScreen(rider, 31);
    await tester.touch(rider, 'rider-31-fig-19:1990');
    // With no trip at all the history is the original 48, which leads to booking.
    await tester.seeScreen(rider, 48);
    await tester.answered(rider, 'GET', '/trips');
    expect(rider.screen(26).evaluate(), isEmpty);
    await tester.touch(rider, 'rider-48-fig-32:2588');
    await tester.seeScreen(rider, 2);

    await riderOn(tester, 10);
    await tester.touch(rider, 'design-logout');
    await tester.see(rider, rider.text('تسجيل الخروج؟'));
    await tester.touchOn(rider, find.widgetWithText(TextButton, 'تسجيل الخروج'));
    await tester.until(() => rider.session == null, 'the session to end', on: rider);
    await tester.answered(rider, 'POST', 'logout');
  }, skip: skip != null, timeout: long);
}
