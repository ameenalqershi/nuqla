import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;

import 'support/journeys.dart';
import 'support/live.dart';
import 'support/rider_steps.dart';

/// One trip on the three apps at the same time. The staff page stays open on the trip, and nobody presses
/// anything there: every state must arrive by itself. Each test continues where the one before it stopped.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, second = Phone.none, control = Phone.none;
  const riderName = 'راكبة المتابعة', captainName = 'كابتن المتابعة', secondName = 'كابتن الاحتياط';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 8)), soon = Duration(seconds: 20);

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, captain, second, control) = (Phone('rider'), Phone('captain'), Phone('captain'), Phone('control'));
    }
  });

  /// The next test starts with newly opened apps: the rider at home, the captains waiting for an offer.
  Future<void> table(WidgetTester tester, {bool both = false, int staff = 3}) async {
    final old = [rider, captain, control, if (both) second];
    rider = Phone('rider', again: rider);
    captain = Phone('captain', again: captain);
    control = Phone('control', again: control);
    if (both) second = Phone('captain', again: second);
    await tester.show([rider, captain, control, if (both) second],
        screens: {rider: 2, captain: 1, control: staff, if (both) second: 1});
    for (final p in old) {
      p.dispose();
    }
  }

  Future<void> accept(WidgetTester tester, Phone by) async {
    await tester.seeScreen(by, 2);
    await tester.touch(by, 'captain-02-fig-19:2128');
    await tester.seeScreen(by, 3);
    await tester.seeScreen(rider, 33);
  }

  /// The trip booked last, opened by staff from the first row of 3.
  Future<void> staffOpen(WidgetTester tester, String state) async {
    await tester.see(control, control.containing(state));
    await tester.touch(control, 'control-03-fig-19:2208');
    await tester.seeScreen(control, 4);
    await tester.see(control, control.text(state));
  }

  Future<void> riderGivesUp(WidgetTester tester, String from) async {
    await tester.touch(rider, from);
    await tester.seeScreen(rider, 38);
    await tester.touch(rider, 'design-field-cancellation-reason');
    await tester.touchOn(rider, rider.text('تغيّرت خطتي'));
    await tester.settled([rider]);
  }

  testWidgets('staff leave a trip open, and every step of the rider and the captain arrives on their page', (tester) async {
    await tester.show([rider, captain, control]);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerSignsIn(control);
    await tester.ownerApproves(control, captainName);
    await tester.opens(captain, 53);
    await tester.captainGoesOnline(captain);

    // The list of trips is open and empty before the rider books.
    await tester.opens(control, 3);
    await tester.settled([control]);
    await tester.riderBooks(rider, newName: riderName);
    await tester.seeScreen(captain, 2);
    await staffOpen(tester, 'قيد البحث');
    await tester.see(control, control.text('لم يُسند كابتن'));

    await accept(tester, captain);
    await tester.see(control, control.text('الكابتن في الطريق'), within: soon);
    await tester.see(control, control.text(captainName));

    await tester.touch(captain, 'captain-03-fig-19:2132');
    await tester.seeScreen(captain, 4);
    await tester.touch(captain, 'captain-04-fig-19:2134');
    await tester.seeScreen(captain, 5);
    await tester.seeScreen(rider, 34);
    await tester.see(control, control.text('وصل الكابتن'), within: soon);

    await tester.touch(rider, 'rider-34-fig-19:2084');
    await tester.seeScreen(rider, 35);
    await tester.until(() => startCode(rider) != null, 'the start code', on: rider);
    await tester.write(captain, 'trip-start-input', startCode(rider)!);
    await tester.touch(captain, 'captain-05-fig-19:2136');
    await tester.seeScreen(captain, 6);
    await tester.seeScreen(rider, 36);
    await tester.see(control, control.text('جارية'), within: soon);

    // The page of events, left open, gets the last one.
    await tester.touch(control, 'control-04-fig-32:2846');
    await tester.seeScreen(control, 69);
    await tester.see(control, control.text('بدء الرحلة'));
    await tester.drives(captain, Gps.babYemen);
    await tester.touch(captain, 'captain-06-fig-19:2138');
    await tester.seeScreen(captain, 7);
    await tester.seeScreen(rider, 9);
    await tester.see(control, control.text('إنهاء الرحلة'), within: soon);
    await tester.opens(control, 4);
    await tester.see(control, control.text('مكتملة'), within: soon);
    await tester.see(control, control.containing('800 ر.ي'));
    await tester.touch(captain, 'captain-07-fig-19:2140');
    await tester.seeScreen(captain, 28);
    await tester.touch(captain, 'rating-star-4');
    await tester.touch(captain, 'captain-28-fig-19:2142');
    await tester.seeScreen(captain, 1);
  }, skip: skip != null, timeout: long);

  testWidgets('a shared link follows the trip until the rider stops it', (tester) async {
    String? copied;
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, (call) async {
      if (call.method == 'Clipboard.setData') copied = (call.arguments as Map)['text'] as String;
      return null;
    });
    addTearDown(() => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(SystemChannels.platform, null));
    await table(tester);
    await tester.riderBooks(rider);
    await accept(tester, captain);
    await tester.touch(rider, 'safety-reach');
    await tester.touchOn(rider, rider.text('مشاركة الرحلة'));
    await tester.seeScreen(rider, 57);
    await tester.touch(rider, 'rider-57-local-1-None-20-754');
    await tester.touchOn(rider, rider.text('نسخ الرابط'));
    await tester.until(() => copied != null, 'the link', on: rider);
    final token = Uri.parse(copied!).fragment;
    expect(token, matches(RegExp(r'^[0-9A-F]{64}$')));

    // Whoever holds the link reads the state of the trip, and nothing about the people on it.
    Future<http.Response> friend() async => (await tester.runAsync(() => http.get(
      Live.server.api.replace(path: '/api/v1/shared-trip', queryParameters: {'token': token}))))!;
    final open = await friend();
    expect(open.statusCode, 200, reason: open.body);
    expect((jsonDecode(open.body) as Map)['status'], anyOf('assigned', 'arriving'));
    expect(open.body, isNot(contains(riderName)));
    expect(open.body, isNot(contains('+967')));

    await tester.touch(rider, 'safety-share-stop');
    await tester.touch(rider, 'change-stop');
    await tester.see(rider, rider.containing('توقفت مشاركة الرحلة'));
    expect((await friend()).statusCode, 410);
    await tester.opens(rider, 33);

    await riderGivesUp(tester, 'rider-33-fig-32:2622');
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeScreen(rider, 50);
    await tester.until(() => captain.screen(3).evaluate().isEmpty, 'the captain to leave the cancelled trip', on: captain);
  }, skip: skip != null, timeout: long);

  testWidgets('staff cancel a trip on its way: both phones leave it and are told', (tester) async {
    await table(tester);
    await tester.riderBooks(rider);
    await accept(tester, captain);
    await staffOpen(tester, 'الكابتن في الطريق');
    await tester.touch(control, 'control-04-fig-19:2218');
    await tester.seeScreen(control, 40);
    await tester.touch(control, 'control-40-local-5-69-20-272');
    await tester.touchOn(control, control.text('قرار العمليات'));
    await tester.see(control, control.containing('دون رسوم'));
    await tester.touch(control, 'control-40-local-5-69-20-754');
    await tester.answered(control, 'POST', '/actions');
    await tester.until(() => captain.screen(3).evaluate().isEmpty, 'the captain to leave the cancelled trip', on: captain, within: soon);
    await tester.until(() => rider.screen(33).evaluate().isEmpty, 'the rider to leave the cancelled trip', on: rider, within: soon);
  }, skip: skip != null, timeout: long);

  testWidgets('the captain is refused a cancelled offer, and a rider who cancels while searching frees everybody', (tester) async {
    await table(tester);
    await tester.riderBooks(rider);
    await tester.seeScreen(captain, 2);
    await riderGivesUp(tester, 'rider-32-fig-19:2078');
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeScreen(rider, 50);
    await tester.until(() => captain.screen(2).evaluate().isEmpty, 'the offer to leave the captain', on: captain, within: soon);
    await tester.seeScreen(captain, 38);
    await tester.see(control, control.containing('ملغاة'), within: soon);

    // The captain is free: the next request reaches them at once.
    await table(tester);
    await tester.riderBooks(rider);
    await accept(tester, captain);
    // Still where the last trip ended: the captain is told so, and goes to the rider first.
    await tester.touch(captain, 'captain-03-fig-19:2132');
    await tester.see(captain, captain.containing('لم تصل بعد إلى نقطة الالتقاء'));
    await tester.drives(captain, Gps.tahrir);
    await tester.touch(captain, 'captain-03-fig-19:2132');
    await tester.seeScreen(captain, 4);
    // The captain has arrived when the rider gives up: the page names the fee before anything is decided.
    await tester.touch(captain, 'captain-04-fig-19:2134');
    await tester.seeScreen(captain, 5);
    await tester.seeScreen(rider, 34);
    await tester.opens(rider, 38);
    await tester.touch(rider, 'design-field-cancellation-reason');
    await tester.touchOn(rider, rider.text('تغيّرت خطتي'));
    await tester.settled([rider]);
    // Within the free minutes: the page says so before the rider decides.
    await tester.see(rider, rider.text('0 ر.ي'));
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeScreen(rider, 50);
    await tester.until(() => captain.screen(5).evaluate().isEmpty, 'the captain to leave the cancelled trip', on: captain, within: soon);
    await tester.seeScreen(captain, 1);
    await tester.see(captain, captain.text('أنت متصل'));
  }, skip: skip != null, timeout: long);

  testWidgets('staff give the trip to another captain while all four apps stay open', (tester) async {
    await tester.show([second]);
    await tester.captainJoins(second, name: secondName);
    await table(tester, staff: 1);
    await tester.ownerApproves(control, secondName);
    await tester.riderBooks(rider);
    await accept(tester, captain);
    final waiting = second;
    second = Phone('captain', again: waiting);
    await tester.show([rider, captain, control, second], screens: {second: 53});
    waiting.dispose();
    await tester.captainGoesOnline(second);
    await tester.opens(control, 3);
    await staffOpen(tester, 'الكابتن في الطريق');
    await tester.touch(control, 'control-04-fig-19:2218');
    await tester.seeScreen(control, 40);
    await tester.touch(control, 'control-40-fig-19:2220');
    await tester.seeScreen(control, 5);
    await tester.see(control, control.text(secondName));
    await tester.touch(control, 'control-05-candidate-0');
    await tester.touch(control, 'design-field-reassign-reason');
    await tester.touchOn(control, control.text('الكابتن غير متاح'));
    await tester.touch(control, 'control-05-fig-19:2228');
    await tester.answered(control, 'POST', '/reassign');
    // The first captain is told and sent home without a press.
    await tester.until(() => captain.screen(3).evaluate().isEmpty, 'the first captain to leave the trip', on: captain, within: soon);
    await accept(tester, second);
    await tester.see(rider, rider.text(secondName), within: soon);
    await riderGivesUp(tester, 'rider-33-fig-32:2622');
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeScreen(rider, 50);
  }, skip: skip != null, timeout: long);
}
