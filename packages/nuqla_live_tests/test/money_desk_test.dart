import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';

/// Money and safety decisions that need two members of staff, pressed on the original screens
/// and read back by newly opened apps. Each test continues where the one before it stopped.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, control = Phone.none, colleague = Phone.none;
  const riderName = 'راكب المال', captainName = 'كابتن المال', colleagueName = 'زميل الاعتماد';
  final skip = Live.skip;
  Staff? desk;
  const long = Timeout(Duration(minutes: 12));

  /// Closes the apps and opens them again, on any screen. The colleague's phone only when asked.
  Future<void> reopen(WidgetTester tester, {int? r, int? c, int? o, int? k}) async {
    final old = [rider, captain, control, if (k != null) colleague];
    rider = Phone('rider', again: rider);
    captain = Phone('captain', again: captain);
    control = Phone('control', again: control);
    if (k != null) colleague = Phone('control', again: colleague);
    await tester.show([rider, captain, control, if (k != null) colleague],
        screens: {rider: ?r, captain: ?c, control: ?o, colleague: ?k});
    for (final p in old) {
      p.dispose();
    }
  }

  Future<void> answered(WidgetTester tester, Phone phone, String method, String part) => tester.until(
    () => phone.seen.any((e) => e.method == method && e.path.contains(part) && e.status < 300), '$method $part', on: phone);

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, captain, control, colleague) = (Phone('rider'), Phone('captain'), Phone('control'), Phone('control'));
    }
  });

  testWidgets('the owner gives operations pricing and settlements, and a colleague joins', (tester) async {
    await tester.show([rider, captain, control, colleague]);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    await tester.ownerSignsIn(control);
    await tester.ownerApproves(control, captainName);
    await reopen(tester, o: 23, k: 1);
    await tester.see(control, control.text('مشرف العمليات'));
    await tester.ownerWidens(control, 'control-23-fig-19:2348', [2, 3]);
    await reopen(tester, o: 35, k: 1);
    desk = await tester.ownerAddsColleague(control, colleague, name: colleagueName, role: 'مشرف العمليات');
  }, skip: skip != null, timeout: long);

  testWidgets('four cash trips with the same rider raise one review, which staff decide without blocking anyone', (tester) async {
    await reopen(tester, c: 53);
    await tester.captainGoesOnline(captain);
    for (var trip = 0; trip < 4; trip++) {
      await reopen(tester, r: 2, c: 1);
      await tester.cashTrip(rider, captain, newName: trip == 0 ? riderName : null);
    }

    // The server looks for unusual patterns every minute; staff learn of it on screen 20.
    const label = 'رحلات متكررة مع الراكب نفسه';
    await tester.passes(const Duration(minutes: 1));
    await reopen(tester, o: 20);
    await tester.see(control, control.containing('1 للمراجعة'));
    await tester.touch(control, 'control-20-fig-19:2330');
    await tester.choose(control, label);
    await tester.seeScreen(control, 42);
    await tester.see(control, control.text('4 رحلات مع الراكب نفسه خلال يوم'));
    expect(control.text('بانتظار المراجعة').evaluate(), isNotEmpty);
    await tester.touch(control, 'control-42-fig-32:2968');
    await tester.choose(control, 'رحلات متفق عليها');
    await tester.see(control, control.containing('لا يوقف هذا الحساب'));
    await tester.touchOn(control, control.text('حفظ القرار'));
    await answered(tester, control, 'POST', '/fraud-reviews/');
    await tester.see(control, control.text('مؤكدة • رحلات متفق عليها'));

    // A newly opened app reads the decision, and the colleague cannot take it again.
    await reopen(tester, c: 1, k: 20);
    await tester.touch(colleague, 'control-20-fig-19:2330');
    await tester.choose(colleague, label);
    await tester.seeScreen(colleague, 42);
    await tester.see(colleague, colleague.text('مؤكدة • رحلات متفق عليها'));
    await tester.touch(colleague, 'control-42-fig-32:2968');
    await tester.see(colleague, colleague.containing('اتُخذ القرار'));
    // The review blocks nobody: the captain is still online.
    await tester.see(captain, captain.text('أنت متصل'));
  }, skip: skip != null, timeout: Timeout(Duration(minutes: 20)));

  testWidgets('when the week ends, one person asks to approve the settlement, another approves, and the payment is recorded', (tester) async {
    // A week passes at once; the server's weekly job prepares the one captain's settlement.
    final made = await tester.passes(const Duration(days: 7));
    expect(made.settlements, 1);

    // A week is longer than a staff session: both desks open on the sign-in page, and sign in again.
    await reopen(tester, o: 1, k: 1);
    await tester.seeScreen(control, 38);
    await tester.ownerSignsIn(control);
    await tester.staffSignsIn(colleague, desk!);

    Future<void> openSettlement(Phone desk, {bool paid = false}) async {
      await tester.touch(desk, 'control-26-fig-19:2372');
      await tester.seeScreen(desk, 28);
      await tester.touch(desk, 'control-28-local-1-15-20-650');
      await tester.seeScreen(desk, 15);
      await tester.touch(desk, paid ? 'control-15-fig-19:2288' : 'control-15-fig-19:2286');
      await tester.choose(desk, captainName);
      await tester.seeScreen(desk, 33);
    }

    await reopen(tester, o: 26);
    await openSettlement(control);
    await tester.see(control, control.text('طلب الاعتماد'));
    expect(control.text(captainName).evaluate(), isNotEmpty);
    await tester.touch(control, 'control-33-fig-19:2400');
    await tester.seeScreen(control, 48);
    await tester.touch(control, 'control-48-fig-32:2890');
    await tester.seeScreen(control, 55);
    await answered(tester, control, 'POST', '/approval-requests');

    // The person who asked cannot approve.
    await reopen(tester, o: 26);
    await openSettlement(control);
    await tester.seeRefused(control, 'بانتظار موظف آخر');
    await tester.touch(control, 'control-33-fig-19:2400');
    await tester.pump(const Duration(seconds: 1));
    expect(control.screen(48).evaluate(), isEmpty);

    await reopen(tester, k: 26);
    await openSettlement(colleague);
    await tester.see(colleague, colleague.text('مراجعة الاعتماد'));
    await tester.touch(colleague, 'control-33-fig-19:2400');
    await tester.choose(colleague, 'اعتماد التسوية');
    await tester.seeScreen(colleague, 48);
    await tester.touch(colleague, 'control-48-fig-32:2890');
    await tester.seeScreen(colleague, 55);
    await answered(tester, colleague, 'POST', '/decision');

    await reopen(tester, o: 26);
    await openSettlement(control);
    await tester.see(control, control.text('تسجيل السداد'));
    await tester.touch(control, 'control-33-fig-19:2400');
    await tester.choose(control, 'محفظة إلكترونية');
    await tester.see(control, control.key('change-value'));
    await tester.enterText(control.key('change-value'), ' TRX-77 ');
    await tester.touch(control, 'change-next');
    await tester.see(control, control.text('محفظة إلكترونية • TRX-77'));
    await tester.touch(control, 'control-48-fig-32:2890');
    await tester.seeScreen(control, 55);

    await reopen(tester, o: 26);
    await openSettlement(control, paid: true);
    await tester.see(control, control.text('تم السداد'));
    expect(control.text('TRX-77').evaluate(), isNotEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('a new commission waits for a colleague, who applies exactly what was proposed', (tester) async {
    await reopen(tester, o: 13);
    await answered(tester, control, 'GET', '/pricing-rules');
    await tester.settled([control]);
    await tester.touch(control, 'control-13-fig-32:2830');
    await tester.seeScreen(control, 58);
    const review = 'control-58-fig-32:2920';
    // More than all of the fare is refused before anything is sent.
    await tester.write(control, 'control-commission-rate', '101');
    await tester.touch(control, review);
    await tester.pump(const Duration(seconds: 1));
    expect(control.key('change-send').evaluate(), isEmpty);
    tester.refusedHere(control, 'commission over 100%');
    await tester.write(control, 'control-commission-rate', '12.5');
    await tester.touch(control, 'control-58-start');
    // Not tomorrow: a run that crosses midnight in Yemen would approve a start that has passed.
    await tester.touchOn(control, control.containing('بعد يومين •'));
    await tester.touch(control, review);
    await tester.see(control, control.text('العمولة: من 15% إلى 12.5%'));
    await tester.touch(control, 'change-send');
    await tester.seeScreen(control, 13);
    await tester.see(control, control.containing('بانتظار الاعتماد'));

    await reopen(tester, k: 13);
    await answered(tester, colleague, 'GET', '/pricing-rules');
    await tester.see(colleague, colleague.containing('بانتظار الاعتماد'));
    await tester.touch(colleague, 'control-13-fig-19:2272');
    await tester.seeScreen(colleague, 30);
    await tester.touch(colleague, 'control-30-fig-32:2878');
    await tester.see(colleague, colleague.text('العمولة: من 15% إلى 12.5%'));
    await tester.touch(colleague, 'change-approve');
    await tester.seeScreen(colleague, 49);

    await reopen(tester, o: 13);
    await answered(tester, control, 'GET', '/pricing-rules');
    await tester.settled([control]);
    expect(control.containing('بانتظار الاعتماد').evaluate(), isEmpty, reason: control.shown);
    await tester.touch(control, 'control-13-fig-32:2830');
    await tester.seeScreen(control, 58);
    await tester.see(control, control.containing('12.5'));
  }, skip: skip != null, timeout: long);
}
