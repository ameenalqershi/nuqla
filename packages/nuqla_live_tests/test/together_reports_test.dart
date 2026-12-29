import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';
import 'support/rider_steps.dart';

/// What the rider and the captain did is what staff read: a paid trip reaches the reports and their file,
/// and a waiting request reaches the captain's demand map. Tests continue one another.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, owner = Phone.none;
  const captainName = 'كابتن التقارير', riderName = 'راكبة التقارير';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 8));

  setUp(() {
    if (skip == null && rider == Phone.none) (rider, captain, owner) = (Phone('rider'), Phone('captain'), Phone('control'));
  });

  Future<void> table(WidgetTester tester, {int riderOn = 2, int captainOn = 1}) async {
    final old = [rider, captain, owner];
    rider = Phone('rider', again: rider);
    captain = Phone('captain', again: captain);
    owner = Phone('control', again: owner);
    await tester.show([rider, captain, owner], screens: {captain: captainOn, rider: riderOn});
    for (final p in old) {
      p.dispose();
    }
    await tester.seeScreen(owner, 1);
    await tester.settled([rider, captain, owner]);
  }

  testWidgets('a paid trip is counted on the open staff page and in the reports', (tester) async {
    await tester.show([rider, captain, owner]);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerSignsIn(owner);
    await tester.ownerApproves(owner, captainName);
    await table(tester, captainOn: 53);
    await tester.captainGoesOnline(captain);
    await tester.cashTrip(rider, captain, newName: riderName);
    // The open page counts the trip by itself.
    await tester.until(() => owner.shown.contains('رحلات اليوم | 1') && owner.shown.contains('إيرادات اليوم | 800 ر.ي'), 'the trip on the home page', on: owner, within: const Duration(seconds: 30));
    await tester.opens(owner, 22);
    await tester.touch(owner, 'control-22-fig-32:2852');
    await tester.seeScreen(owner, 45);
    await tester.settled([owner]);
    for (final line in ['إجمالي الرحلات | 1', '1 • 100%', '0 • 0%', 'متوسط الأجرة | 800 ر.ي']) {
      expect(owner.shown, contains(line));
    }
    await tester.opens(owner, 46);
    await tester.settled([owner]);
    for (final line in ['الإيرادات الإجمالية | 800 ر.ي', 'صافي عمولة المنصة | 120 ر.ي', 'مستحقات الكباتن | 680 ر.ي', 'مدفوعات نقدية | 100%']) {
      expect(owner.shown, contains(line));
    }
  }, skip: skip != null, timeout: long);

  testWidgets('the report is made as a file, opened and shared', (tester) async {
    await table(tester);
    for (final (format, type) in [('CSV', 'text/csv'), ('PDF', 'application/pdf')]) {
      await tester.opens(owner, 22);
      await tester.touch(owner, 'control-22-fig-32:2862');
      await tester.choose(owner, 'الرحلات');
      await tester.seeScreen(owner, 36);
      await tester.touch(owner, 'control-36-report-format');
      await tester.choose(owner, format);
      await tester.touch(owner, 'control-36-fig-32:2886');
      await tester.seeScreen(owner, 53, within: const Duration(seconds: 60));
      await tester.touch(owner, 'control-53-fig-32:2906');
      await tester.settled([owner]);
      if (format == 'CSV') {
        // The rows are read in the app before anything is saved.
        expect(owner.shown, contains('عدد السجلات | 1'));
        expect(owner.shown, contains('إجمالي الأجرة | 800 ر.ي'));
        await tester.touchOn(owner, owner.text('حفظ الملف أو مشاركته'));
        await tester.settled([owner]);
      }
      await tester.until(() => owner.saved.isNotEmpty && owner.saved.last.type == type, 'the saved $format file', on: owner);
      expect(owner.saved.last.size, greaterThan(100));
    }
  }, skip: skip != null, timeout: long);

  testWidgets('a request without a captain shows on the demand map', (tester) async {
    await table(tester);
    await tester.touch(captain, 'captain-01-fig-19:2118');
    await tester.settled([captain]);
    await tester.opens(captain, 10);
    await tester.see(captain, captain.containing('الآن'));
    await tester.see(captain, captain.text('لا توجد طلبات بانتظار كابتن الآن'));
    await tester.opens(captain, 53);
    await tester.captainGoesOnline(captain);

    // The captain refuses a request; until another one takes it, it is demand on the map.
    await tester.riderBooks(rider);
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-32:2696');
    await tester.seeScreen(captain, 52);
    await tester.touch(captain, 'captain-52-local-2-None-20-120');
    await tester.touch(captain, 'captain-52-fig-32:2762');
    await tester.seeScreen(captain, 1);
    await tester.opens(captain, 10);
    await tester.until(() => captain.containing(' الآن').evaluate().isNotEmpty && captain.text('لا توجد طلبات بانتظار كابتن الآن').evaluate().isEmpty, 'the waiting request on the map', on: captain, within: const Duration(seconds: 30));
    await tester.touch(rider, 'rider-32-fig-19:2078');
    await tester.seeScreen(rider, 38);
    await tester.touch(rider, 'design-field-cancellation-reason');
    await tester.touchOn(rider, rider.text('تغيّرت خطتي'));
    await tester.settled([rider]);
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeScreen(rider, 50);
    await tester.see(captain, captain.text('لا توجد طلبات بانتظار كابتن الآن'), within: const Duration(seconds: 30));
    await tester.opens(captain, 53);
  }, skip: skip != null, timeout: long);

  testWidgets('a saved address is moved, and is found where it moved to', (tester) async {
    await table(tester);
    Future<void> found(String place) async {
      await tester.touch(rider, 'design-select-address');
      await tester.write(rider, 'query', place);
      await tester.touch(rider, 'design-search-submit');
      await tester.see(rider, rider.containing(place));
      await tester.touch(rider, 'rider-29-fig-19:2046');
      await tester.seeScreen(rider, 14);
      await tester.touch(rider, 'rider-14-fig-19:2036');
      await tester.seeScreen(rider, 21);
    }

    await tester.touch(rider, 'rider-02-fig-19:1984');
    await tester.seeScreen(rider, 14);
    await found('عدن');
    await tester.answered(rider, 'POST', '/me/places');
    // The saved list opens the place itself; the same address then moves instead of being added.
    await tester.touch(rider, 'design-saved-0');
    await tester.seeScreen(rider, 14);
    await found('باب اليمن');
    await tester.answered(rider, 'PUT', '/me/places/');
    await tester.see(rider, rider.containing('باب اليمن'));
    expect(rider.containing('عدن').evaluate(), isEmpty);
  }, skip: skip != null, timeout: long);
}
