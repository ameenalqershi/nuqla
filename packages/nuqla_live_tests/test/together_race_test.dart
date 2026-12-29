import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;

import 'support/journeys.dart';
import 'support/live.dart';

/// Two people decide the same thing at the same moment. One of them wins, the other is told,
/// and every phone ends on the same truth. Tests continue one another.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, second = Phone.none, owner = Phone.none, desk = Phone.none;
  const captainName = 'كابتن السباق', secondName = 'كابتن الاعتماد', deskName = 'مشرفة السباق', riderName = 'راكب السباق';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 8)), soon = Duration(seconds: 30);

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, captain, second, owner, desk) =
          (Phone('rider'), Phone('captain'), Phone('captain'), Phone('control'), Phone('control'));
    }
  });

  Future<void> table(WidgetTester tester, {int captainOn = 1}) async {
    final old = [rider, captain, owner, desk];
    rider = Phone('rider', again: rider);
    captain = Phone('captain', again: captain);
    owner = Phone('control', again: owner);
    desk = Phone('control', again: desk);
    await tester.show([rider, captain, owner, desk], screens: {captain: captainOn});
    for (final p in old) {
      p.dispose();
    }
    await tester.settled([rider, captain, owner, desk]);
  }

  Future<List<String>> trips(WidgetTester tester) async {
    final reply = (await tester.runAsync(() => http.get(
      Live.server.api.replace(path: '/api/v1/trips', queryParameters: {'limit': '50'}),
      headers: {'authorization': 'Bearer ${rider.session!.accessToken}'})))!;
    expect(reply.statusCode, 200, reason: reply.body);
    return [for (final t in (jsonDecode(reply.body) as Map)['items'] as List) (t as Map)['status'] as String];
  }

  Future<void> givesUp(WidgetTester tester) async {
    await tester.opens(rider, 38);
    await tester.touch(rider, 'design-field-cancellation-reason');
    await tester.touchOn(rider, rider.text('تغيّرت خطتي'));
    await tester.settled([rider]);
  }

  testWidgets('a hurried second press books and accepts once', (tester) async {
    await tester.show([rider, captain, owner, desk]);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerSignsIn(owner);
    await tester.ownerApproves(owner, captainName);
    await tester.opens(owner, 23);
    await tester.ownerWidens(owner, 'control-23-fig-19:2348', [5]);
    await tester.opens(owner, 35);
    await tester.ownerAddsColleague(owner, desk, name: deskName, role: 'مشرف العمليات');
    await table(tester, captainOn: 53);
    await tester.captainGoesOnline(captain);
    await tester.riderPrices(rider);
    await tester.touch(rider, 'rider-04-fig-19:2058');
    await tester.see(rider, rider.text('ما اسمك؟'));
    await tester.enterText(rider.key('change-value'), riderName);
    await tester.atOnce((rider, 'change-next'), (rider, 'change-next'));
    await tester.seeScreen(captain, 2);
    await tester.atOnce((captain, 'captain-02-fig-19:2128'), (captain, 'captain-02-fig-19:2128'));
    await tester.seeScreen(captain, 3);
    await tester.seeScreen(rider, 33);
    await tester.settled([rider, captain]);
    expect(await trips(tester), ['assigned']);
  }, skip: skip != null, timeout: long);

  testWidgets('staff cancel at the moment the captain arrives', (tester) async {
    await table(tester);
    await tester.seeScreen(captain, 3);
    await tester.drives(captain, Gps.tahrir);
    await tester.touch(captain, 'captain-03-fig-19:2132');
    await tester.seeScreen(captain, 4);
    await tester.opens(desk, 3);
    await tester.touch(desk, 'control-03-fig-19:2208');
    await tester.seeScreen(desk, 4);
    await tester.touch(desk, 'control-04-fig-19:2218');
    await tester.seeScreen(desk, 40);
    await tester.touch(desk, 'control-40-local-5-69-20-272');
    await tester.touchOn(desk, desk.text('قرار العمليات'));
    await tester.settled([desk]);
    await tester.atOnce((desk, 'control-40-local-5-69-20-754'), (captain, 'captain-04-fig-19:2134'));
    await tester.settled([rider, captain, desk], quiet: const Duration(seconds: 3));
    final state = (await trips(tester)).first;
    if (state == 'arrived') {
      // The captain won. Staff read the new state and cancel it again.
      await tester.seeScreen(captain, 5);
      await tester.seeScreen(rider, 34);
      await givesUp(tester);
      await tester.touch(rider, 'rider-38-fig-32:2562');
    }
    await tester.until(() => captain.open.last == 1, 'the captain to be free', on: captain, within: soon);
    await tester.until(() => rider.screen(33).evaluate().isEmpty && rider.screen(34).evaluate().isEmpty, 'the rider to be free', on: rider, within: soon);
    expect((await trips(tester)).first, 'cancelled');
  }, skip: skip != null, timeout: long);

  testWidgets('a rider cancels at the moment the captain accepts', (tester) async {
    await table(tester);
    await tester.riderBooks(rider);
    await tester.seeScreen(captain, 2);
    await givesUp(tester);
    await tester.atOnce((rider, 'rider-38-fig-32:2562'), (captain, 'captain-02-fig-19:2128'));
    await tester.settled([rider, captain], quiet: const Duration(seconds: 3));
    if ((await trips(tester)).first != 'cancelled') {
      // The captain won: the rider is told that the trip changed, and may still give it up.
      await tester.settled([rider]);
      await tester.touch(rider, 'rider-38-fig-32:2562');
    }
    await tester.seeScreen(rider, 50);
    await tester.until(() => captain.screen(3).evaluate().isEmpty && captain.screen(2).evaluate().isEmpty, 'the captain to be free', on: captain, within: soon);
    expect((await trips(tester)).first, 'cancelled');
    // Free for the next rider at once.
    await tester.opens(rider, 2);
    await tester.riderBooks(rider, paysAsBefore: true);
    await tester.seeScreen(captain, 2);
    await tester.opens(rider, 32);
    await givesUp(tester);
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeScreen(rider, 50);
  }, skip: skip != null, timeout: long);

  testWidgets('two desks approve one captain at the same moment', (tester) async {
    await tester.show([second]);
    await tester.captainJoins(second, name: secondName);
    await table(tester);
    await tester.ownerApproves(owner, secondName, decide: false);
    await tester.ownerApproves(desk, secondName, decide: false);
    await tester.atOnce((owner, 'control-08-fig-32:2828'), (desk, 'control-08-fig-32:2828'));
    await tester.settled([owner, desk], quiet: const Duration(seconds: 3));
    // One decision stands; the other desk is told that the record changed, and nothing is lost.
    expect([owner.open.last, desk.open.last]..sort(), [49, 51]);
    final waiting = second;
    second = Phone('captain', again: waiting);
    await tester.show([rider, captain, owner, desk, second], screens: {second: 53});
    waiting.dispose();
    await tester.captainGoesOnline(second);
  }, skip: skip != null, timeout: long);
}
