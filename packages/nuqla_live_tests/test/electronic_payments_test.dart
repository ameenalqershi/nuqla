// Live host: sandbox payments
import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';

/// Electronic money on the original screens, against the server with its trial provider. The provider
/// decides by the last two whole rials: 13 is refused, 14 stays pending, anything else succeeds after
/// three seconds. Only these phones switch payments on: infra/apps keeps them off for release.
/// Each test continues where the one before it stopped.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  const on = {'PAYMENTS'};
  var rider = Phone.none, friend = Phone.none, captain = Phone.none, control = Phone.none, colleague = Phone.none;
  const riderName = 'راكب المحفظة', captainName = 'كابتن المحفظة';
  var friendNumber = '';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 12));

  /// Closes the apps and opens them again, on any screen.
  Future<void> reopen(WidgetTester tester, {int? r, int? f, int? c, int? o, int? k}) async {
    final old = [rider, captain, control, if (f != null) friend, if (k != null) colleague];
    rider = Phone('rider', again: rider);
    captain = Phone('captain', again: captain);
    control = Phone('control', again: control);
    if (f != null) friend = Phone('rider', again: friend);
    if (k != null) colleague = Phone('control', again: colleague);
    await tester.show([rider, captain, control, if (f != null) friend, if (k != null) colleague],
        screens: {rider: ?r, captain: ?c, control: ?o, friend: ?f, colleague: ?k});
    for (final p in old) {
      p.dispose();
    }
  }

  Future<void> answered(WidgetTester tester, Phone phone, String method, String part) => tester.until(
    () => phone.seen.any((e) => e.method == method && e.path.contains(part) && e.status < 300), '$method $part', on: phone);

  /// Screens 17, 18 and 23: an amount, its review, and a provider.
  Future<void> topUp(WidgetTester tester, String amount) async {
    await tester.seeScreen(rider, 17);
    await tester.write(rider, 'epay-top-amount', amount);
    await tester.touch(rider, 'rider-17-fig-19:2024');
    await tester.seeScreen(rider, 18);
    await tester.see(rider, rider.containing('${amount.replaceAllMapped(RegExp(r'\B(?=(\d{3})+$)'), (_) => ',')} ر.ي'));
    await tester.touch(rider, 'rider-18-fig-19:2026');
    await tester.seeScreen(rider, 23);
    await tester.touch(rider, 'rider-23-local-3-None-20-206');
    await tester.touch(rider, 'rider-23-fig-32:2626');
  }

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, friend, captain, control, colleague) = (Phone('rider', switchedOn: on), Phone('rider', switchedOn: on),
          Phone('captain', switchedOn: on), Phone('control', switchedOn: on), Phone('control', switchedOn: on));
    }
  });

  testWidgets('a top-up is charged once, a pending one can be asked about, and a refused one tried again', (tester) async {
    await tester.show([rider, friend]);
    await tester.riderSignsIn(rider);
    friendNumber = await tester.riderSignsIn(friend);

    await reopen(tester, r: 7);
    await tester.see(rider, rider.containing('تجريبي'));
    await tester.touch(rider, 'rider-07-fig-19:2014');
    await topUp(tester, '5000');
    await tester.seeScreen(rider, 45);
    // The provider answers after three seconds; the app follows it by itself.
    await tester.seeScreen(rider, 44, within: const Duration(seconds: 40));
    await tester.see(rider, rider.containing('5,000 ر.ي'));

    // An amount ending in 14 stays with the provider: the rider asks again, and it still waits.
    await reopen(tester, r: 17);
    await topUp(tester, '1014');
    await tester.seeScreen(rider, 45);
    final asked = rider.seen.where((e) => e.method == 'GET' && e.path.contains('/payments/')).length;
    await tester.touch(rider, 'rider-45-fig-32:2578');
    await tester.until(() => rider.seen.where((e) => e.method == 'GET' && e.path.contains('/payments/')).length > asked,
        'the status to be read again', on: rider);
    expect(rider.screen(44).evaluate(), isEmpty);

    // An amount ending in 13 is refused, and says why. Trying again starts a new top-up.
    await reopen(tester, r: 17);
    await topUp(tester, '1013');
    await tester.seeScreen(rider, 43, within: const Duration(seconds: 40));
    await tester.seeRefused(rider, 'لا يكفي');
    await tester.touch(rider, 'rider-43-fig-32:2570');
    await tester.until(() => rider.screen(43).evaluate().isEmpty, 'the retry to leave the refusal', on: rider);

    // A newly opened app reads the balance: only the first top-up counts.
    await reopen(tester, r: 7);
    await tester.see(rider, rider.containing('5,000 ر.ي'));
  }, skip: skip != null, timeout: long);

  testWidgets('a transfer reaches the friend named by the server, and the tip share is kept', (tester) async {
    await reopen(tester, r: 7);
    await tester.touch(rider, 'rider-07-fig-32:2550');
    await tester.seeScreen(rider, 53);
    await tester.write(rider, 'epay-send-phone', '123');
    await tester.touch(rider, 'rider-53-fig-32:2556');
    await tester.seeRefused(rider, 'اكتب رقم هاتف يمني صحيحًا');
    await tester.write(rider, 'epay-send-phone', friendNumber);
    await tester.write(rider, 'epay-send-amount', '500');
    await tester.touch(rider, 'rider-53-fig-32:2556');
    await tester.seeScreen(rider, 55);
    await tester.touch(rider, 'rider-55-local-1-7-20-754');
    await tester.see(rider, rider.text('تم التحويل'));

    await tester.touch(rider, 'rider-07-fig-32:2552');
    await tester.seeScreen(rider, 25);
    await tester.touch(rider, 'rider-25-local-4-None-20-267');
    await tester.touch(rider, 'rider-25-fig-32:2554');
    await tester.seeScreen(rider, 7);
    await answered(tester, rider, 'PUT', '/preferences');

    await reopen(tester, r: 7, f: 7);
    await tester.see(friend, friend.containing('500 ر.ي'));
    await tester.see(rider, rider.containing('4,500 ر.ي'));
    await tester.touch(rider, 'rider-07-fig-32:2552');
    await tester.seeScreen(rider, 25);
    await tester.until(() => rider.seen.any((e) => e.path.endsWith('/preferences') && e.method == 'GET'), 'the preferences', on: rider);
    await tester.settled([rider]);
    expect(rider.containing('محددة').evaluate(), isNotEmpty, reason: rider.shown);
  }, skip: skip != null, timeout: long);

  testWidgets('a trip is paid from the wallet, and the captain withdraws what he earned', (tester) async {
    // A new captain opens the app on its first page, not on the home of a working captain.
    await reopen(tester);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerSignsIn(control);
    await tester.ownerApproves(control, captainName);
    await reopen(tester, r: 2, c: 53);
    await tester.captainGoesOnline(captain);
    await tester.cashTrip(rider, captain, newName: riderName, collect: false);

    // The trip has ended and the captain has not taken the cash: the rider pays the fare from the wallet.
    await tester.seeScreen(rider, 9);
    await tester.touch(rider, 'rider-09-fig-32:2558');
    await tester.seeScreen(rider, 22);
    await tester.touch(rider, 'rider-22-local-3-None-20-191');
    await tester.touch(rider, 'rider-22-local-4-None-20-754');
    await tester.touch(rider, 'change-pay');
    await tester.seeScreen(rider, 44, within: const Duration(seconds: 40));
    await tester.see(rider, rider.containing('دُفعت أجرة رحلتك'));

    await reopen(tester, c: 9);
    await tester.touch(captain, 'captain-09-fig-19:2156');
    await tester.seeScreen(captain, 26);
    await tester.write(captain, 'epay-out-amount', '100');
    await tester.write(captain, 'epay-out-phone', '771234567');
    await tester.touch(captain, 'epay-out-wallet');
    await tester.touchOn(captain, captain.text('جيب (تجريبي)'));
    await tester.touch(captain, 'captain-26-fig-32:2718');
    await tester.touch(captain, 'change-send');
    await tester.seeScreen(captain, 39);
    await tester.see(captain, captain.text('100 ر.ي • قيد المراجعة'));
    await reopen(tester, c: 9);
    await tester.see(captain, captain.containing('100 ر.ي'));
  }, skip: skip != null, timeout: Timeout(Duration(minutes: 15)));

  testWidgets('staff match a provider record, and a refund waits for a second person', (tester) async {
    // The accountant's role holds refunds and matching from the start.
    await reopen(tester, o: 35, k: 1);
    await tester.ownerAddsColleague(control, colleague, name: 'محاسب المحفظة', role: 'المحاسب');

    // Every answer of the provider is a record staff can match.
    await reopen(tester, o: 15);
    await tester.touch(control, 'control-15-fig-19:2290');
    // The list names the record by its own reference; its page shows the provider's.
    await tester.choose(control, 'جيب (تجريبي)');
    await tester.seeScreen(control, 43);
    await tester.see(control, control.containing('SBX-'));
    await tester.see(control, control.text('متطابقة'));
    await tester.touch(control, 'control-43-fig-32:2970');
    await tester.seeScreen(control, 48);
    await tester.touch(control, 'control-48-fig-32:2890');
    await tester.see(control, control.text('معتمدة'));

    // A part of the fare goes back to the wallet: one asks, the other decides.
    double? balance() => switch (RegExp(r'رصيد المحفظة \| ([0-9.,]+) ر\.ي').firstMatch(rider.shown)) {
      final m? => double.parse(m.group(1)!.replaceAll(',', '')),
      _ => null,
    };
    await reopen(tester, o: 17, r: 7);
    await tester.until(() => balance() != null, 'the wallet balance', on: rider);
    await tester.settled([rider, control]);
    final before = balance()!;
    await tester.settled([control]);
    await tester.touch(control, 'control-17-fig-19:2308');
    await tester.choose(control, 'طلب استرداد جديد');
    await tester.choose(control, 'أجرة رحلة');
    await tester.seeScreen(control, 34);
    await tester.touch(control, 'epay-back-amount');
    await tester.see(control, control.key('change-value'));
    await tester.enterText(control.key('change-value'), '801');
    await tester.touch(control, 'change-next');
    await tester.seeRefused(control, 'لا يتجاوز');
    await tester.touch(control, 'epay-back-amount');
    await tester.enterText(control.key('change-value'), '300');
    await tester.touch(control, 'change-next');
    await tester.touch(control, 'epay-back-reason');
    await tester.choose(control, 'مبلغ غير صحيح');
    await tester.touch(control, 'epay-back-method');
    await tester.choose(control, 'محفظة نقلة');
    await tester.touch(control, 'control-34-fig-19:2404');
    await tester.seeScreen(control, 48);
    await tester.touch(control, 'control-48-fig-32:2890');
    await tester.seeScreen(control, 17);

    await reopen(tester, k: 17);
    await tester.settled([colleague]);
    // The only waiting refund is the first row.
    await tester.touch(colleague, 'control-17-fig-19:2304');
    await tester.seeScreen(colleague, 34);
    await tester.touch(colleague, 'control-34-fig-19:2404');
    await tester.choose(colleague, 'اعتماد الاسترداد');
    await tester.seeScreen(colleague, 48);
    await tester.touch(colleague, 'control-48-fig-32:2890');
    // Decided: the desk is back on its list, with nothing left waiting.
    await tester.seeScreen(colleague, 17);
    await tester.see(colleague, colleague.text('لا توجد طلبات معلقة'));

    // The rider's newly opened app has the money back.
    await reopen(tester, r: 7);
    await tester.until(() => balance() == before + 300, 'the 300 back in the wallet, from ${before.toStringAsFixed(2)}',
        on: rider, within: const Duration(seconds: 40));
  }, skip: skip != null, timeout: long);
}
