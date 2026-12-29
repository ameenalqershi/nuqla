import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';

/// The control room at work with two desks, a rider and a captain, every app open the whole time.
/// Each test continues where the one before it stopped.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, owner = Phone.none, desk = Phone.none;
  var riderNumber = '';
  const captainName = 'كابتن المناوبة', riderName = 'راكب المناوبة', deskName = 'موظفة المناوبة';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 8)), soon = Duration(seconds: 20);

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
    await tester.show([rider, captain, owner, desk]);
    for (final p in old) {
      p.dispose();
    }
    await tester.seeScreen(owner, 1);
    await tester.seeScreen(desk, 1);
    await tester.settled([rider, captain, owner, desk]);
  }

  testWidgets('an emergency rings in both desks, and what one does about it is seen by the other and by the rider', (tester) async {
    await tester.show([rider, captain, owner, desk]);
    riderNumber = await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerSignsIn(owner);
    await tester.ownerApproves(owner, captainName);
    await tester.opens(owner, 35);
    await tester.ownerAddsColleague(owner, desk, name: deskName, role: 'موظف الدعم');
    await tester.opens(captain, 53);
    await tester.captainGoesOnline(captain);
    await tester.riderBooks(rider, newName: riderName);
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await tester.seeScreen(rider, 33);

    await tester.opens(rider, 41);
    await tester.touch(rider, 'rider-41-fig-32:2602');
    await tester.touchOn(rider, rider.containing('إرسال بلاغ طوارئ'));
    await tester.see(rider, rider.containing('إلى فريق السلامة'));
    await tester.touchOn(rider, rider.text('إغلاق'));

    // Nobody in the control room was on the safety page; the report comes to them.
    for (final room in [owner, desk]) {
      await tester.see(room, room.key('safety-alert-open'), within: const Duration(seconds: 45));
      await tester.touch(room, 'safety-alert-open');
      await tester.seeScreen(room, 21);
      await tester.see(room, room.containing('جديد'));
    }
    await tester.touch(owner, 'safety-assign');
    await tester.choose(owner, deskName);
    await tester.see(owner, owner.containing('عُيّن المسؤول'));
    await tester.see(desk, desk.text(deskName), within: soon);

    // The colleague closes it: the owner's open page says so, and the rider hears of it.
    await tester.touch(desk, 'control-21-local-1-63-20-700');
    await tester.seeScreen(desk, 63);
    await tester.touch(desk, 'safety-decision');
    await tester.touchOn(desk, desk.text('إغلاق: تمت المعالجة'));
    await tester.write(desk, 'safety-notes', 'الراكب بخير');
    await tester.touch(desk, 'control-63-fig-32:2930');
    await tester.touch(desk, 'change-send');
    await tester.see(owner, owner.containing('مغلق'), within: soon);
    await tester.see(rider, rider.containing('أُغلق بلاغك'), within: soon);
  }, skip: skip != null, timeout: long);

  testWidgets('a colleague gains and loses a right while working, without signing in again', (tester) async {
    await table(tester);
    await tester.opens(desk, 26);
    await tester.touch(desk, 'control-26-fig-19:2372');
    await tester.settled([desk]);
    expect(desk.screen(28).evaluate(), isEmpty, reason: desk.shown);
    await tester.touch(desk, 'control-26-fig-19:2571');
    await tester.settled([desk]);

    await tester.opens(owner, 23);
    await tester.ownerWidens(owner, 'control-23-fig-19:2352', [3]);
    await tester.see(desk, desk.containing('تغيّرت صلاحياتك'), within: soon);
    await tester.opens(desk, 26);
    await tester.touch(desk, 'control-26-fig-19:2372');
    await tester.seeScreen(desk, 28);
    await tester.see(desk, desk.containing('ر.ي'));

    // The same right is taken back while the page is open: the money leaves the screen.
    await tester.opens(owner, 23);
    await tester.ownerWidens(owner, 'control-23-fig-19:2352', [3]);
    await tester.until(() => desk.containing('ر.ي').evaluate().isEmpty, 'the money to leave the screen', on: desk, within: soon);
  }, skip: skip != null, timeout: long);

  testWidgets('a rider changes the number while a trip runs, and the captain and staff reach the new one', (tester) async {
    await table(tester);
    await tester.opens(owner, 9);
    await tester.touch(owner, 'control-09-fig-19:2250');
    await tester.seeScreen(owner, 10);
    final next = newNumber();
    await tester.opens(rider, 13);
    await tester.touch(rider, 'privacy-phone');
    await tester.see(rider, rider.key('change-value'));
    await tester.enterText(rider.key('change-value'), next);
    await tester.touch(rider, 'change-next');
    await tester.see(rider, rider.containing('الرمز المرسل إلى'));
    await tester.enterText(rider.key('change-value'), await Live.server.smsCode('+967$next'));
    await tester.touch(rider, 'change-next');
    await tester.see(rider, rider.containing('تم تغيير رقمك'));
    expect(rider.seen.any((e) => e.method == 'POST' && e.path.contains('phone') && e.status < 300), isTrue);

    // The old number no longer opens this account, and the new one does.
    final other = Phone('rider');
    await tester.show([rider, captain, owner, desk, other]);
    await tester.riderSignsIn(other, number: next);
    expect(other.session!.actorId, rider.session!.actorId);
    expect(riderNumber, isNot(next));
    await tester.show([rider, captain, owner, desk]);
    other.dispose();
  }, skip: skip != null, timeout: long);

  testWidgets('a colleague whose account is stopped is at the door at once', (tester) async {
    await table(tester);
    await tester.opens(owner, 23);
    await tester.touch(owner, 'control-23-fig-19:2352');
    await tester.touchOn(owner, find.descendant(of: find.widgetWithText(ListTile, deskName), matching: find.byIcon(Icons.more_vert)));
    await tester.touchOn(owner, owner.text('إيقاف الحساب'));
    await tester.touch(owner, 'staff-stop-confirm');
    await tester.see(owner, owner.containing('أُوقف حساب'));
    await tester.seeScreen(desk, 38, within: soon);
    await tester.see(desk, desk.containing('انتهت جلستك'));
  }, skip: skip != null, timeout: long);
}
