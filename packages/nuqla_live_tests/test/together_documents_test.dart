import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';

/// A licence ends while its captain works: the captain hears of it before, is taken off duty on the day,
/// sends a new copy, and drives again once staff approve it. Tests continue one another.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, owner = Phone.none;
  const captainName = 'كابتن الوثائق';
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

  testWidgets('a captain whose licence ends tomorrow is told while working', (tester) async {
    await tester.show([rider, captain, owner]);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName, endsTomorrow: true);
    await tester.ownerSignsIn(owner);
    await tester.ownerApproves(owner, captainName);
    await table(tester, captainOn: 53);
    await tester.captainGoesOnline(captain);
    await tester.settled([captain]);
    await tester.passes(const Duration(minutes: 1));
    await tester.see(captain, captain.containing('إحدى وثائقك تنتهي قريبًا'), within: soon);
  }, skip: skip != null, timeout: long);

  testWidgets('on the day it ends the open page goes off duty and says why, and work cannot start', (tester) async {
    await table(tester);
    await tester.see(captain, captain.text('أنت متصل'));
    await tester.passes(const Duration(days: 2));
    await tester.see(captain, captain.containing('انتهت صلاحية إحدى وثائقك'), within: soon);
    await tester.see(captain, captain.text('غير متصل'), within: const Duration(seconds: 90));
    await tester.settled([captain]);
    // Nobody reviews anything now, so the page asks for the new copy, and work leads to it.
    await tester.see(captain, captain.text('ارفع نسخة سارية من وثيقتك'), within: soon);
    await tester.touch(captain, 'captain-21-fig-19:2120');
    await tester.seeScreen(captain, 16);
    await tester.see(captain, captain.containing('ارفع نسخة سارية لتعود إلى العمل'));
  }, skip: skip != null, timeout: long);

  testWidgets('a new copy that staff approve puts the captain back to work', (tester) async {
    await table(tester, captainOn: 16);
    await tester.see(captain, captain.text('منتهية الصلاحية'));
    await tester.touch(captain, 'captain-16-fig-19:2178');
    await tester.seeScreen(captain, 34);
    await tester.touch(captain, 'captain-34-expiry');
    await tester.accepts(captain, later: true);
    await tester.touch(captain, 'captain-34-image');
    await tester.touch(captain, 'document-image-gallery');
    await tester.see(captain, captain.text('تم اختيار الصورة'));
    await tester.touch(captain, 'captain-34-fig-19:2200');
    await tester.seeScreen(captain, 16, within: const Duration(seconds: 60));
    await tester.see(captain, captain.containing('قيد المراجعة'));
    await tester.ownerSignsIn(owner);
    await tester.touch(owner, 'control-01-fig-19:2431');
    await tester.touch(owner, 'control-26-fig-19:2368');
    await tester.settled([owner]);
    await tester.see(owner, owner.containing('1 بانتظار المراجعة'));
    await tester.touch(owner, 'control-06-fig-32:2822');
    await tester.see(owner, owner.text(captainName));
    await tester.touch(owner, 'control-68-fig-32:2948');
    await tester.seeScreen(owner, 8);
    await tester.see(owner, owner.text('اسحب لأعلى لبقية الوثائق'));
    await tester.swipeUp(owner);
    await tester.see(owner, owner.containing('قيد المراجعة'));
    await tester.touch(owner, 'control-08-document-0');
    await tester.see(owner, owner.key('document-file-viewer'));
    await tester.touchOn(owner, owner.text('إغلاق'));
    await tester.touch(owner, 'control-08-fig-32:2828');
    await tester.seeScreen(owner, 49, within: const Duration(seconds: 40));
    await tester.see(captain, captain.containing('معتمدة • حتى 2027/02/15'), within: soon);
    await tester.opens(captain, 53);
    await tester.captainGoesOnline(captain);
  }, skip: skip != null, timeout: long);
}
