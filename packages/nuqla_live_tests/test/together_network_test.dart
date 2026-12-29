import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;

import 'support/journeys.dart';
import 'support/live.dart';

/// Weak networks. The server does what was asked but its answer is lost, or a phone has no network at all
/// while the others go on: nothing happens twice, and every phone finds the truth again by itself.
/// Tests continue one another.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, owner = Phone.none;
  const captainName = 'كابتن الشبكة', riderName = 'راكب الشبكة';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 8)), soon = Duration(seconds: 30);

  setUp(() {
    if (skip == null && rider == Phone.none) (rider, captain, owner) = (Phone('rider'), Phone('captain'), Phone('control'));
  });

  Future<void> table(WidgetTester tester, {int captainOn = 1}) async {
    final old = [rider, captain, owner];
    rider = Phone('rider', again: rider);
    captain = Phone('captain', again: captain);
    owner = Phone('control', again: owner);
    await tester.show([rider, captain, owner], screens: {captain: captainOn});
    for (final p in old) {
      p.dispose();
    }
    await tester.settled([rider, captain, owner]);
  }

  /// How many trips the server holds for this rider, whatever the phones show.
  Future<int> trips(WidgetTester tester) async {
    final reply = (await tester.runAsync(() => http.get(
      Live.server.api.replace(path: '/api/v1/trips', queryParameters: {'limit': '50'}),
      headers: {'authorization': 'Bearer ${rider.session!.accessToken}'})))!;
    expect(reply.statusCode, 200, reason: reply.body);
    return ((jsonDecode(reply.body) as Map)['items'] as List).length;
  }

  /// Presses [action]; the answer to the change on [path] never arrives. The phone gets to [next]
  /// by itself, or says what happened and gets there with a second press.
  Future<void> lost(WidgetTester tester, Phone phone, String action, String path, int next) async {
    phone.losesAnswerTo = path;
    await tester.touch(phone, action);
    await tester.until(() => phone.losesAnswerTo == null, 'the lost answer of $path', on: phone);
    await tester.settled([phone]);
    if (phone.screen(next).evaluate().isEmpty) {
      await tester.see(phone, phone.containing('تعذّر الاتصال'));
      await tester.touch(phone, action);
    }
    await tester.seeScreen(phone, next);
  }

  testWidgets('a trip whose every answer is lost once is still one trip with one fare', (tester) async {
    await tester.show([rider, captain, owner]);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerSignsIn(owner);
    await tester.ownerApproves(owner, captainName);
    await table(tester, captainOn: 53);
    await tester.captainGoesOnline(captain);

    // The first booking names the rider; its answer arrives. The second one is the subject.
    await tester.riderPrices(rider);
    rider.losesAnswerTo = '/trips';
    await tester.touch(rider, 'rider-04-fig-19:2058');
    await tester.see(rider, rider.text('ما اسمك؟'));
    await tester.enterText(rider.key('change-value'), riderName);
    await tester.touch(rider, 'change-next');
    await tester.until(() => rider.losesAnswerTo == null, 'the lost booking', on: rider);
    await tester.settled([rider]);
    if (rider.screen(4).evaluate().isNotEmpty) {
      await tester.see(rider, rider.containing('تعذّر الاتصال'));
      await tester.touch(rider, 'rider-04-fig-19:2058');
    }
    await tester.until(() => rider.screen(32).evaluate().isNotEmpty || rider.screen(33).evaluate().isNotEmpty, 'the search', on: rider);
    expect(await trips(tester), 1);

    await tester.seeScreen(captain, 2);
    await lost(tester, captain, 'captain-02-fig-19:2128', '/accept', 3);
    await tester.seeScreen(rider, 33);
    await tester.drives(captain, Gps.tahrir);
    await lost(tester, captain, 'captain-03-fig-19:2132', '/actions', 4);
    await tester.touch(captain, 'captain-04-fig-19:2134');
    await tester.seeScreen(captain, 5);
    await tester.seeScreen(rider, 34);
    await tester.touch(rider, 'rider-34-fig-19:2084');
    await tester.seeScreen(rider, 35);
    await tester.until(() => startCode(rider) != null, 'the start code', on: rider);
    await tester.write(captain, 'trip-start-input', startCode(rider)!);
    await lost(tester, captain, 'captain-05-fig-19:2136', '/actions', 6);
    await tester.drives(captain, Gps.babYemen);
    await lost(tester, captain, 'captain-06-fig-19:2138', '/actions', 7);
    await tester.until(() => captain.seen.any((e) => e.path.endsWith('/financial-summary') && e.status == 200), 'the fare', on: captain);
    await tester.settled([captain]);
    await lost(tester, captain, 'captain-07-fig-19:2140', '/cash', 28);
    expect(await trips(tester), 1);
  }, skip: skip != null, timeout: long);

  testWidgets('a rider without a network during the trip finds it where it is when the network returns', (tester) async {
    await table(tester);
    await tester.riderBooks(rider);
    await tester.seeScreen(captain, 2);
    rider.offline = true;
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await tester.seeScreen(captain, 3);
    await tester.seeScreen(rider, 46, within: soon);
    await tester.drives(captain, Gps.tahrir);
    await tester.touch(captain, 'captain-03-fig-19:2132');
    await tester.seeScreen(captain, 4);
    rider.offline = false;
    await tester.seeScreen(rider, 34, within: soon);

    // Now the captain is the one without a network, and the rider gives the trip up meanwhile.
    captain.offline = true;
    await tester.seeScreen(captain, 22, within: soon);
    await tester.opens(rider, 38);
    await tester.touch(rider, 'design-field-cancellation-reason');
    await tester.touchOn(rider, rider.text('تغيّرت خطتي'));
    await tester.settled([rider]);
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeScreen(rider, 50);
    captain.offline = false;
    await tester.until(() => captain.screen(22).evaluate().isEmpty && captain.screen(4).evaluate().isEmpty, 'the captain to leave the cancelled trip', on: captain, within: soon);
    await tester.settled([captain]);
  }, skip: skip != null, timeout: long);

  testWidgets('a session whose renewal is lost on the way ends with its reason, and the rider signs in again', (tester) async {
    await table(tester);
    rider.losesAnswerTo = '/auth/refresh';
    await tester.passes(const Duration(minutes: 16));
    await tester.until(() => rider.losesAnswerTo == null, 'the lost renewal', on: rider, within: soon);
    await tester.settled([rider], quiet: const Duration(seconds: 3));
    // Using one renewal token twice ends the session, as documented in identity.md; the person is told so.
    await tester.seeScreen(rider, 1);
    await tester.see(rider, rider.containing('انتهت جلستك'));
  }, skip: skip != null, timeout: long);
}
