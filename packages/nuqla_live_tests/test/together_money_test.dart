// Live host: sandbox payments
import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';
import 'support/rider_steps.dart';

/// Money moving between people whose apps are all open: what one side does must reach the other side's page
/// by itself. The trial provider decides (see electronic_payments_test). Each test continues the one before it.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  const on = {'PAYMENTS'};
  var rider = Phone.none, friend = Phone.none, captain = Phone.none, control = Phone.none, desk = Phone.none;
  const riderName = 'راكب الحساب', captainName = 'كابتن الحساب', deskName = 'محاسبة الحساب';
  var friendNumber = '';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 10)), soon = Duration(seconds: 25);

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, friend, captain, control, desk) = (Phone('rider', switchedOn: on), Phone('rider', switchedOn: on),
          Phone('captain', switchedOn: on), Phone('control', switchedOn: on), Phone('control', switchedOn: on));
    }
  });

  /// The next test starts with every app opened again, still signed in.
  Future<void> table(WidgetTester tester, {bool people = true}) async {
    final old = [rider, friend, if (people) ...[captain, control, desk]];
    rider = Phone('rider', again: rider);
    friend = Phone('rider', again: friend);
    if (people) {
      captain = Phone('captain', again: captain);
      control = Phone('control', again: control);
      desk = Phone('control', again: desk);
    }
    await tester.show([rider, captain, control, desk]);
    for (final p in old) {
      p.dispose();
    }
    if (people) {
      await tester.seeScreen(control, 1);
      await tester.seeScreen(desk, 1);
      await tester.settled([rider, captain, control, desk]);
    }
  }

  Future<void> topUp(WidgetTester tester, String amount) async {
    await tester.touch(rider, 'rider-07-fig-19:2014');
    await tester.seeScreen(rider, 17);
    await tester.write(rider, 'epay-top-amount', amount);
    await tester.touch(rider, 'rider-17-fig-19:2024');
    await tester.seeScreen(rider, 18);
    await tester.touch(rider, 'rider-18-fig-19:2026');
    await tester.seeScreen(rider, 23);
    await tester.touch(rider, 'rider-23-local-3-None-20-206');
    await tester.touch(rider, 'rider-23-fig-32:2626');
    await tester.seeScreen(rider, 44, within: const Duration(seconds: 40));
    await tester.touch(rider, 'rider-44-fig-32:2574');
    await tester.seeScreen(rider, 7);
  }

  double? balance(Phone p) => switch (RegExp(r'(?:رصيد المحفظة|الرصيد المتاح) \| ([0-9.,]+) ر\.ي').firstMatch(p.shown)) {
    final m? => double.parse(m.group(1)!.replaceAll(',', '')),
    _ => null,
  };

  /// Staff answer the only waiting withdrawal, from the page that says one is waiting.
  Future<void> answer(WidgetTester tester, String choice) async {
    await tester.see(desk, desk.text('بانتظار الاعتماد: 1'), within: soon);
    await tester.touch(desk, 'control-15-fig-19:2292');
    await tester.choose(desk, 'قيد المراجعة');
    await tester.choose(desk, choice);
    await tester.seeScreen(desk, 48);
    await tester.touch(desk, 'control-48-fig-32:2890');
    await tester.seeScreen(desk, 15);
    await tester.see(desk, desk.text('لا توجد طلبات معلقة'), within: soon);
  }

  Future<void> askWithdrawal(WidgetTester tester, String amount, {String? phone}) async {
    await tester.touch(captain, 'captain-09-fig-19:2156');
    await tester.seeScreen(captain, 26);
    await tester.settled([captain]);
    await tester.write(captain, 'epay-out-amount', amount);
    if (phone != null) {
      await tester.write(captain, 'epay-out-phone', phone);
      await tester.touch(captain, 'epay-out-wallet');
      await tester.touchOn(captain, captain.text('جيب (تجريبي)'));
    }
    await tester.touch(captain, 'captain-26-fig-32:2718');
    await tester.touch(captain, 'change-send');
    await tester.seeScreen(captain, 39);
  }

  testWidgets('an invitation code passes between two riders, and a transfer appears on the open wallet', (tester) async {
    await tester.show([rider, friend]);
    await tester.riderSignsIn(rider);
    friendNumber = await tester.riderSignsIn(friend);
    await tester.opens(rider, 28);
    await tester.settled([rider]);
    final code = RegExp(r'(?<![A-Z0-9])[A-Z0-9]{6,12}(?![A-Z0-9])').firstMatch(rider.shown)?.group(0);
    expect(code, isNotNull, reason: rider.shown);
    await tester.opens(friend, 19);
    await tester.write(friend, 'promo-code', code!);
    await tester.touch(friend, 'rider-19-fig-19:2110');
    await tester.seeRefused(friend, 'سُجّلت دعوة صديقك');

    await tester.opens(friend, 7);
    await tester.until(() => balance(friend) == 0, 'an empty wallet', on: friend);
    await tester.opens(rider, 7);
    await tester.see(rider, rider.containing('تجريبي'));
    await topUp(tester, '5000');
    await tester.touch(rider, 'rider-07-fig-32:2550');
    await tester.seeScreen(rider, 53);
    await tester.write(rider, 'epay-send-phone', friendNumber);
    await tester.write(rider, 'epay-send-amount', '500');
    await tester.touch(rider, 'rider-53-fig-32:2556');
    await tester.seeScreen(rider, 55);
    await tester.touch(rider, 'rider-55-local-1-7-20-754');
    await tester.see(rider, rider.text('تم التحويل'));
    // The friend's wallet was open, and nobody touched it.
    await tester.until(() => balance(friend) == 500, 'the transfer on the open wallet', on: friend, within: soon);
    await tester.until(() => balance(rider) == 4500, 'the rest on the sender\'s wallet', on: rider, within: soon);
  }, skip: skip != null, timeout: long);

  testWidgets('a fare paid from the wallet and a tip reach the captain, with a receipt that says the same', (tester) async {
    await table(tester, people: false);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerSignsIn(control);
    await tester.ownerApproves(control, captainName);
    await tester.opens(control, 35);
    await tester.ownerAddsColleague(control, desk, name: deskName, role: 'المحاسب');
    await tester.opens(rider, 2);
    await tester.opens(captain, 53);
    await tester.captainGoesOnline(captain);
    await tester.cashTrip(rider, captain, newName: riderName, collect: false);
    await tester.seeScreen(rider, 9);
    await tester.touch(rider, 'rider-09-fig-32:2558');
    await tester.seeScreen(rider, 22);
    await tester.touch(rider, 'rider-22-local-3-None-20-191');
    await tester.touch(rider, 'rider-22-local-4-None-20-754');
    await tester.touch(rider, 'change-pay');
    await tester.seeScreen(rider, 44, within: const Duration(seconds: 40));
    // The captain was looking at the fare to collect: the page closes, and says not to take cash.
    await tester.see(captain, captain.containing('لا تستلم منه نقدًا'), within: soon);
    await tester.until(() => captain.screen(7).evaluate().isEmpty, 'the page to close', on: captain);

    await tester.touch(rider, 'rider-44-fig-32:2576');
    await tester.seeScreen(rider, 60);
    await tester.see(rider, rider.text('ناجحة'));
    await tester.opens(rider, 26);
    await tester.touch(rider, 'rider-26-fig-19:2096');
    await tester.seeScreen(rider, 9);
    await tester.touch(rider, 'rider-09-fig-32:2558');
    await tester.seeScreen(rider, 56);
    await tester.see(rider, rider.containing('800 ر.ي'));
    await tester.opens(captain, 9);
    await tester.until(() => balance(captain) == 680, 'the captain\'s share', on: captain, within: soon);
    await tester.touch(rider, 'epay-tip');
    await tester.choose(rider, '10%');
    await tester.see(rider, rider.containing('وصلت إكراميتك'));
    await tester.until(() => balance(captain) == 760, 'the tip on the open wallet of the captain', on: captain, within: soon);
  }, skip: skip != null, timeout: long);

  testWidgets('withdrawals: the waiting captain sees the approval and the refusal, and corrects the account', (tester) async {
    await table(tester);
    await tester.opens(desk, 15);
    await tester.see(desk, desk.text('لا توجد طلبات معلقة'));
    await tester.opens(captain, 9);
    await askWithdrawal(tester, '100', phone: '771234567');
    await answer(tester, 'اعتماد التحويل');
    await tester.seeScreen(captain, 40, within: const Duration(seconds: 40));
    await tester.touch(captain, 'captain-40-fig-32:2738');
    await tester.seeScreen(captain, 9);
    await tester.until(() => balance(captain) == 660, 'the rest after the withdrawal', on: captain, within: soon);

    await askWithdrawal(tester, '200');
    await answer(tester, 'بيانات المحفظة غير صحيحة');
    await tester.seeScreen(captain, 41, within: const Duration(seconds: 40));
    await tester.see(captain, captain.containing('رقم المحفظة غير صحيح'));
    // The captain corrects the saved account, and the money is whole again.
    await tester.touch(captain, 'captain-41-fig-32:2740');
    await tester.seeScreen(captain, 26);
    await tester.settled([captain]);
    await tester.touch(captain, 'epay-out-wallet');
    await tester.choose(captain, 'تعديل رقم');
    await tester.see(captain, captain.key('change-value'));
    await tester.enterText(captain.key('change-value'), '777654321');
    await tester.touch(captain, 'change-next');
    await tester.see(captain, captain.text('عُدّل رقم المحفظة'));
    await tester.opens(captain, 51);
    await tester.see(captain, captain.containing('ناجحة'));
    await tester.see(captain, captain.containing('مرفوضة'));
    await tester.opens(captain, 9);
    await tester.until(() => balance(captain) == 660, 'the refused money back', on: captain, within: soon);
  }, skip: skip != null, timeout: long);

  testWidgets('a refund asked by one and approved by another returns to the rider\'s open wallet', (tester) async {
    await table(tester);
    await tester.opens(rider, 7);
    await tester.until(() => balance(rider) != null, 'the wallet', on: rider);
    await tester.settled([rider]);
    final before = balance(rider)!;
    await tester.opens(desk, 17);
    await tester.see(desk, desk.text('لا توجد طلبات معلقة'));
    await tester.opens(control, 17);
    await tester.settled([control]);
    await tester.touch(control, 'control-17-fig-19:2308');
    await tester.choose(control, 'طلب استرداد جديد');
    await tester.choose(control, 'أجرة رحلة');
    await tester.seeScreen(control, 34);
    await tester.touch(control, 'epay-back-amount');
    await tester.see(control, control.key('change-value'));
    await tester.enterText(control.key('change-value'), '300');
    await tester.touch(control, 'change-next');
    await tester.touch(control, 'epay-back-reason');
    await tester.choose(control, 'مبلغ غير صحيح');
    await tester.touch(control, 'epay-back-method');
    await tester.choose(control, 'محفظة فائد');
    await tester.touch(control, 'control-34-fig-19:2404');
    await tester.seeScreen(control, 48);
    await tester.touch(control, 'control-48-fig-32:2890');
    await tester.seeScreen(control, 17);

    // The request comes to the colleague's open list.
    await tester.until(() => desk.text('لا توجد طلبات معلقة').evaluate().isEmpty, 'the request on the open list', on: desk, within: soon);
    await tester.touch(desk, 'control-17-fig-19:2304');
    await tester.seeScreen(desk, 34);
    await tester.touch(desk, 'control-34-fig-19:2404');
    await tester.choose(desk, 'اعتماد الاسترداد');
    await tester.seeScreen(desk, 48);
    await tester.touch(desk, 'control-48-fig-32:2890');
    await tester.seeScreen(desk, 17);
    await tester.until(() => balance(rider) == before + 300, 'the 300 back on the open wallet', on: rider, within: const Duration(seconds: 40));
    await tester.see(control, control.text('لا توجد طلبات معلقة'), within: soon);
  }, skip: skip != null, timeout: long);

  testWidgets('a gateway switched off by staff leaves the riders\' choices, and returns', (tester) async {
    await table(tester);
    await tester.opens(control, 16);
    await tester.see(control, control.containing('ناجحة'));
    Future<void> flip(String said) async {
      await tester.opens(control, 25);
      await tester.touch(control, 'control-25-fig-32:2864');
      await tester.choose(control, 'جيب');
      await tester.seeScreen(control, 74);
      await tester.touch(control, 'control-74-fig-32:2962');
      await tester.touch(control, 'change-switch');
      await tester.see(control, control.text(said));
    }

    await flip('أُوقفت البوابة');
    await tester.opens(rider, 7);
    await tester.touch(rider, 'rider-07-fig-19:2014');
    await tester.seeScreen(rider, 17);
    await tester.settled([rider]);
    expect(rider.containing('جيب').evaluate(), isEmpty, reason: rider.shown);
    await flip('البوابة تعمل الآن');
  }, skip: skip != null, timeout: long);

  testWidgets('an expense is written and then deleted', (tester) async {
    await table(tester);
    await tester.opens(captain, 49);
    await tester.touch(captain, 'captain-49-fig-32:2758');
    await tester.seeScreen(captain, 33);
    await tester.touch(captain, 'expense-category');
    await tester.touchOn(captain, captain.text('الوقود'));
    await tester.write(captain, 'expense-amount', '1500');
    await tester.touch(captain, 'captain-33-local-2-49-20-754');
    await tester.seeScreen(captain, 49);
    await tester.touch(captain, 'expense-row-0');
    await tester.touch(captain, 'change-remove');
    await tester.see(captain, captain.text('حُذف المصروف'));
    await tester.see(captain, captain.text('لا توجد مصروفات بعد'));
    await tester.answered(captain, 'DELETE', '/expenses/');
  }, skip: skip != null, timeout: long);
}
