import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';
import 'support/original_texts.dart';

/// One working day of NUQLA: three people with three phones, one server.
/// Each test continues where the one before it stopped.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, control = Phone.none;
  var riderPhone = '';
  const riderName = 'راكب الاختبار', captainName = 'كابتن الاختبار';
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

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, captain, control) = (Phone('rider'), Phone('captain'), Phone('control'));
    }
  });

  testWidgets('a captain joins with real documents and the owner approves them', (tester) async {
    await tester.show([rider, captain, control]);
    riderPhone = await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    // The last paper opens the review page by itself; behind it, the four papers wait.
    await tester.seeScreen(captain, 36);
    await tester.touch(captain, 'captain-36-fig-32:2724');
    await tester.seeScreen(captain, 16);
    expect(captain.containing('قيد المراجعة').evaluate(), hasLength(4));
    await tester.ownerSignsIn(control);
    await tester.ownerApproves(control, captainName);

    // The captain opens the app again: the papers are now approved.
    await reopen(tester, c: 16);
    await tester.until(() => captain.containing('قيد المراجعة').evaluate().isEmpty &&
        captain.containing('استمارة المركبة').evaluate().isNotEmpty, 'approved papers', on: captain);
    for (final p in [rider, captain, control]) {
      expect(p.seen.where((e) => e.status >= 500), isEmpty);
    }
  }, skip: skip != null, timeout: long);

  testWidgets('a cash trip from booking to both ratings, with the same money in every app', (tester) async {
    await reopen(tester, c: 53);
    await tester.captainGoesOnline(captain);
    await tester.riderBooks(rider, newName: riderName);
    expect(rider.containing('800 ر.ي').evaluate(), isNotEmpty);

    // Nobody presses: the offer opens by itself, with what the captain will earn.
    await tester.seeScreen(captain, 2);
    expect(captain.text('680 ر.ي').evaluate(), isNotEmpty);
    expect(captain.text('باب اليمن').evaluate(), isNotEmpty);
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await tester.seeScreen(captain, 3);
    expect(captain.text(riderName).evaluate(), isNotEmpty);
    await tester.seeScreen(rider, 33);
    await tester.see(rider, rider.text(captainName));

    await tester.touch(captain, 'captain-03-fig-19:2132');
    await tester.seeScreen(captain, 4);
    await tester.touch(captain, 'captain-04-fig-19:2134');
    await tester.seeScreen(captain, 5);
    await tester.seeScreen(rider, 34);
    await tester.touch(rider, 'rider-34-fig-19:2084');
    await tester.seeScreen(rider, 35);
    await tester.until(() => _code(rider) != null, 'the start code', on: rider);
    final code = _code(rider)!;

    // A wrong code does not start the trip.
    await tester.write(captain, 'trip-start-input', code == '111111' ? '222222' : '111111');
    await tester.touch(captain, 'captain-05-fig-19:2136');
    await tester.until(() => captain.seen.any((e) => e.path.endsWith('/actions') && e.body.contains('start_code_invalid')),
        'the refusal of a wrong code', on: captain);
    // The app empties the field for the next attempt.
    await tester.until(() {
      final field = tester.widget<TextField>(captain.key('design-field-trip-start-input'));
      return field.enabled != false && field.controller!.text.isEmpty;
    }, 'an empty code field', on: captain);
    expect(captain.screen(5).evaluate(), isNotEmpty);
    await tester.write(captain, 'trip-start-input', code);
    await tester.touch(captain, 'captain-05-fig-19:2136');
    await tester.seeScreen(captain, 6);
    await tester.seeScreen(rider, 36);

    // The drive, and one more position from the destination itself.
    await tester.drives(captain, Gps.babYemen);
    await tester.touch(captain, 'captain-06-fig-19:2138');
    await tester.seeScreen(captain, 7);
    await tester.see(captain, captain.text('680 ر.ي'));
    expect(captain.text('800 ر.ي').evaluate(), isNotEmpty);
    expect(captain.text('120 ر.ي').evaluate(), isNotEmpty);
    await tester.touch(captain, 'captain-07-fig-19:2140');
    await tester.seeScreen(captain, 28);
    await tester.touch(captain, 'rating-star-4');
    await tester.touch(captain, 'captain-28-fig-19:2142');
    await tester.seeScreen(captain, 1);

    await tester.seeScreen(rider, 9);
    expect(rider.text('800 ر.ي').evaluate(), isNotEmpty);
    await tester.touch(rider, 'rider-09-local-3-37-195-675');
    await tester.seeScreen(rider, 37);
    await tester.touch(rider, 'rating-star-5');
    await tester.touch(rider, 'rider-37-fig-19:2090');
    await tester.until(() => rider.seen.any((e) => e.path.endsWith('/rating') && e.method == 'POST' && e.status == 200),
        'the rating to be saved', on: rider);

    await tester.touch(control, 'control-01-fig-19:2431');
    await tester.touch(control, 'control-26-fig-19:2370');
    await tester.see(control, control.text(riderName));
    await tester.touch(control, 'control-09-fig-19:2250');
    await tester.seeScreen(control, 10);
    await tester.touch(control, 'control-10-fig-19:2258');
    await tester.seeScreen(control, 3);
    await tester.see(control, control.containing('مكتملة'));
  }, skip: skip != null, timeout: long);

  testWidgets('a rider cancels an accepted trip and the captain is told', (tester) async {
    rider.gps.drive(Gps.babYemen, metersPerSecond: 5000);
    await reopen(tester, c: 1);
    await tester.riderBooks(rider, to: 'ميدان التحرير');
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await tester.seeScreen(captain, 3);
    await tester.seeScreen(rider, 33);
    await tester.touch(rider, 'rider-33-fig-32:2622');
    await tester.seeScreen(rider, 38);
    await tester.touch(rider, 'design-field-cancellation-reason');
    await tester.touchOn(rider, rider.text('تغيّرت خطتي'));
    await tester.see(rider, rider.text('0 ر.ي'));
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeScreen(rider, 50);
    await tester.until(() => captain.screen(3).evaluate().isEmpty, 'the captain to leave the cancelled trip', on: captain);
    expect(captain.open.last, 1);
  }, skip: skip != null, timeout: long);

  testWidgets('a rider saves the home address and finds it again', (tester) async {
    await reopen(tester, r: 2);
    await tester.touch(rider, 'rider-02-fig-19:1984');
    await tester.seeScreen(rider, 14);
    await tester.touch(rider, 'design-select-address');
    await tester.write(rider, 'query', 'عدن');
    await tester.touch(rider, 'design-search-submit');
    await tester.touch(rider, 'rider-29-fig-19:2046');
    await tester.seeScreen(rider, 14);
    await tester.touch(rider, 'rider-14-fig-19:2036');
    await tester.until(() => rider.seen.any((e) => e.method == 'POST' && e.path.endsWith('/me/places') && e.status < 300),
        'the place to be saved', on: rider);
    await reopen(tester, r: 21);
    await tester.see(rider, rider.text('المنزل'));
    expect(rider.containing('عدن').evaluate(), isNotEmpty);
    expect(rider.open.last, 21);
  }, skip: skip != null, timeout: long);

  testWidgets('a rider asks support and reads the answer', (tester) async {
    await reopen(tester, r: 41, o: 19);
    await tester.touch(rider, 'rider-41-fig-32:2608');
    await tester.seeScreen(rider, 54);
    await tester.touch(rider, 'support-category');
    await tester.touchOn(rider, rider.text('مشكلة في رحلة'));
    await tester.touch(rider, 'support-message');
    await tester.see(rider, rider.key('support-message-text'));
    await tester.enterText(rider.key('support-message-text'), 'نسيت حقيبتي في السيارة');
    await tester.pump();
    await tester.touch(rider, 'support-message-save');
    await tester.touch(rider, 'rider-54-fig-32:2598');
    await tester.seeScreen(rider, 59);
    await reopen(tester, r: 59, o: 19);
    await tester.until(() => control.containing('T-').evaluate().isNotEmpty, 'the ticket in control', on: control);
    await tester.touch(control, 'control-19-fig-19:2318');
    await tester.seeScreen(control, 41);
    await tester.see(control, control.text('نسيت حقيبتي في السيارة'));
    expect(control.text(riderName).evaluate(), isNotEmpty);
    await tester.touch(control, 'control-41-fig-32:2966');
    await tester.seeScreen(control, 64);
    await tester.touch(control, 'support-message');
    await tester.see(control, control.key('support-message-text'));
    await tester.enterText(control.key('support-message-text'), 'الحقيبة محفوظة لدى الكابتن');
    await tester.pump();
    await tester.touch(control, 'support-message-save');
    await tester.touch(control, 'control-64-fig-32:2932');
    await tester.seeScreen(control, 41);
    await tester.see(control, control.text('الحقيبة محفوظة لدى الكابتن'));

    await reopen(tester, r: 59, o: 1);
    await tester.touch(rider, 'support-row-0');
    await tester.see(rider, rider.text('الحقيبة محفوظة لدى الكابتن'));
  }, skip: skip != null, timeout: long);

  testWidgets('a captain writes an expense, takes a break and ends the shift', (tester) async {
    await reopen(tester, c: 49);
    await tester.touch(captain, 'captain-49-fig-32:2758');
    await tester.seeScreen(captain, 33);
    await tester.touch(captain, 'expense-category');
    await tester.touchOn(captain, captain.text('الوقود'));
    await tester.write(captain, 'expense-amount', '1500');
    await tester.write(captain, 'expense-notes', 'محطة السبعين');
    await tester.touch(captain, 'captain-33-local-2-49-20-754');
    await tester.seeScreen(captain, 49);
    await tester.see(captain, captain.containing('الوقود'));

    await reopen(tester, c: 1);
    await tester.see(captain, captain.text('أنت متصل'));
    await tester.touch(captain, 'captain-01-fig-19:2118');
    await tester.seeScreen(captain, 21);
    await tester.touch(captain, 'captain-21-fig-32:2692');
    await tester.seeScreen(captain, 47);
    await tester.touch(captain, 'captain-47-fig-32:2756');
    await tester.seeScreen(captain, 43);
    await tester.touch(captain, 'captain-43-fig-32:2748');
    await tester.seeScreen(captain, 1);
    await tester.touch(captain, 'captain-01-fig-19:2118');
    await tester.seeScreen(captain, 21);
    await tester.see(captain, captain.text('غير متصل'));
  }, skip: skip != null, timeout: long);

  testWidgets('the owner sends a notice and the captain reads it', (tester) async {
    await reopen(tester, o: 26);
    await tester.touch(control, 'control-26-fig-32:2814');
    await tester.seeScreen(control, 60);
    await tester.write(control, 'notice-title', 'إغلاق طريق');
    await tester.touch(control, 'notice-body');
    await tester.see(control, control.key('change-value'));
    await tester.enterText(control.key('change-value'), 'استخدموا الطريق الشمالي');
    await tester.touch(control, 'change-next');
    await tester.touch(control, 'control-60-fig-32:2924');
    await tester.seeScreen(control, 61);
    await tester.see(control, control.text('استخدموا الطريق الشمالي'));
    await tester.touch(control, 'control-61-fig-32:2926');
    await tester.seeScreen(control, 49);
    final inbox = captain.screens.values.firstWhere((s) => s.title.contains('الإشعارات')).number;
    // The server delivers it in the background; the captain looks again until it is there.
    for (var i = 0; i < 8 && captain.containing('إغلاق طريق').evaluate().isEmpty; i++) {
      await reopen(tester, c: inbox);
      await tester.settled([captain], quiet: const Duration(seconds: 2));
    }
    expect(captain.containing('إغلاق طريق').evaluate(), isNotEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('the owner publishes a discount and the rider applies it', (tester) async {
    await reopen(tester, o: 18);
    await tester.touch(control, 'control-18-fig-19:2316');
    await tester.seeScreen(control, 32);
    await tester.write(control, 'promo-code', 'friday');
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
    await tester.see(control, control.text('FRIDAY'));
    await reopen(tester, r: 27);
    await tester.touch(rider, 'rider-27-fig-19:2102');
    await tester.see(rider, rider.containing('300'));
  }, skip: skip != null, timeout: long);

  testWidgets('every one of the 188 screens opens on real data without an error', (tester) async {
    final problems = <String>[], requests = <String>{};
    for (var n = 1; n <= 75; n++) {
      final shown = <Phone, int>{};
      rider = Phone('rider', again: rider);
      captain = Phone('captain', again: captain);
      control = Phone('control', again: control);
      for (final p in [rider, captain, control]) {
        if (p.screens.containsKey(n)) shown[p] = n;
      }
      final phones = shown.keys.toList();
      await tester.show(phones, screens: shown);
      await tester.settled(phones);
      for (final p in phones) {
        final at = '${p.role} $n';
        requests.addAll(p.seen.map((e) => '${e.method} ${e.path}'));
        if (p.open.isEmpty) problems.add('$at: nothing is open');
        if (p.open.isNotEmpty && p.open.last != (_movesTo[at] ?? n)) problems.add('$at moved to ${p.open}');
        for (final e in p.seen.where((e) => e.status >= 400 && !_expected(e))) {
          problems.add('$at: ${e.method} ${e.path} ${e.status} ${e.body}');
        }
        for (final text in samplesShown(p, n)) {
          problems.add('$at shows a design sample as data: "$text"');
        }
      }
      final error = tester.takeException();
      if (error != null) problems.add('screen $n: $error');
      await tester.pumpWidget(const SizedBox());
      for (final p in [rider, captain, control]) {
        p.dispose();
      }
    }
    expect(problems, isEmpty, reason: problems.join('\n'));
    // The screens really read from the server, not only from the phone.
    expect(requests.length, greaterThan(40));
  }, skip: skip != null, timeout: const Timeout(Duration(minutes: 15)));

  testWidgets('a suspended captain can no longer work', (tester) async {
    await reopen(tester, c: 21, o: 6);
    await tester.touch(control, 'control-06-fig-32:2820');
    // Other files leave their own captains on the same server.
    await tester.touchOn(control, control.text(captainName));
    await tester.seeScreen(control, 7);
    await tester.touch(control, 'control-07-fig-19:2248');
    await tester.seeScreen(control, 39);
    await tester.touch(control, 'control-39-reason');
    await tester.touchOn(control, control.text('سلوك غير لائق'));
    await tester.touch(control, 'control-39-period');
    await tester.touchOn(control, control.text('7 أيام'));
    await tester.write(control, 'control-account-notes', 'شكوى موثقة');
    await tester.touch(control, 'control-39-local-1-48-20-754');
    await tester.seeScreen(control, 48);
    await tester.touch(control, 'control-48-fig-32:2890');
    await tester.seeScreen(control, 55);
    await tester.touch(captain, 'captain-21-fig-19:2120');
    await tester.until(() => captain.seen.any((e) => e.status == 401 || e.status == 403), 'the refusal', on: captain);
    expect(captain.screen(1).evaluate(), isEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('a rider deletes the account with the code that was sent', (tester) async {
    await reopen(tester, r: 52);
    await tester.touch(rider, 'privacy-reason');
    await tester.touchOn(rider, rider.text('الخصوصية'));
    await tester.touch(rider, 'privacy-send');
    await tester.see(rider, rider.key('design-field-privacy-code'));
    await tester.write(rider, 'privacy-code', (await tester.runAsync(() => Live.server.smsCode('+967$riderPhone')))!);
    await tester.touch(rider, 'rider-52-local-1-11-20-754');
    await tester.touch(rider, 'change-delete');
    await tester.touchOn(rider, rider.text('حسنًا'));
    await tester.seeScreen(rider, 1);
  }, skip: skip != null, timeout: long);
}

/// The captain has ended the shift by now, so the working and break screens open the one that is true.
/// Both were used for real in the journeys before this.
const _movesTo = {'captain 1': 21, 'captain 43': 21};

/// A captain who has not finished a shift yet has no last shift.
bool _expected(Exchange e) => e.status == 404 && e.path.endsWith('/captains/me/last-shift');

String? _code(Phone rider) => RegExp(r'(?<!\d)\d{6}(?!\d)').firstMatch(rider.shown.replaceAll(RegExp(r'\d{6,}(?= \|)(?<=• \d+)'), ''))?.group(0);
