import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';

/// The captain's own screens, each pressed the way a captain does, with the wrong case beside the right one:
/// what the app refuses before anything is sent, and what the server refuses. Each test continues where the
/// one before it stopped, except the first, which brings its own new captain.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, control = Phone.none;
  const riderName = 'راكب الشاشات', captainName = 'كابتن الشاشات';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 12));
  var riderNamed = false;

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

  bool answered(Phone phone, String method, String part, {bool ok = true}) =>
      phone.seen.any((e) => e.method == method && e.path.contains(part) && (ok ? e.status < 300 : e.status >= 400));

  Future<void> answers(WidgetTester tester, Phone phone, String method, String part, {bool ok = true}) => tester.until(
    () => answered(phone, method, part, ok: ok), '$method $part ${ok ? 'accepted' : 'refused'}', on: phone);

  /// Writes the long text of a support message in its editor.
  Future<void> describe(WidgetTester tester, Phone phone, String text) async {
    await tester.touch(phone, 'support-message');
    await tester.see(phone, phone.key('support-message-text'));
    await tester.enterText(phone.key('support-message-text'), text);
    await tester.pump();
    await tester.touch(phone, 'support-message-save');
  }

  Future<void> photo(WidgetTester tester, Phone phone, String button) async {
    await tester.touch(phone, button);
    await tester.touch(phone, 'document-image-gallery');
  }

  Future<void> acceptDate(WidgetTester tester, Phone phone) async {
    await tester.see(phone, phone.type(DatePickerDialog));
    final ok = phone.text('OK');
    await tester.touchOn(phone, ok.evaluate().isEmpty ? phone.text('حسنًا') : ok);
    await tester.until(() => phone.type(DatePickerDialog).evaluate().isEmpty, 'the calendar to close', on: phone);
  }

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, captain, control) = (Phone('rider'), Phone('captain'), Phone('control'));
    }
  });

  testWidgets('a captain joins, reads a paper under review, and the owner approves him', (tester) async {
    await tester.show([rider, captain, control]);
    await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    // The last paper opens the review page by itself, and it leads back to the papers.
    await tester.seeScreen(captain, 36);
    await tester.touch(captain, 'captain-36-fig-32:2724');
    await tester.seeScreen(captain, 16);
    // A paper under review opens it again.
    await tester.touch(captain, 'captain-16-fig-19:2176');
    await tester.seeScreen(captain, 36);
    await tester.touch(captain, 'captain-36-fig-32:2724');
    await tester.seeScreen(captain, 16);
    await answers(tester, captain, 'GET', '/captains/me/documents');
    // Before approval he cannot start work: the app reads his state from the server and says why.
    await reopen(tester, c: 21);
    await tester.settled([captain]);
    await tester.see(captain, captain.text('الحساب قيد المراجعة'));
    await tester.touch(captain, 'captain-21-fig-19:2120');
    await tester.seeRefused(captain, 'حسابك قيد المراجعة');
    await tester.settled([captain]);
    expect(captain.seen.where((e) => e.method == 'PUT' && e.path.contains('/captains/me/availability')), isEmpty);
    expect(captain.open.last, 21);
    expect(captain.text('أنت متصل').evaluate(), isEmpty);
    await reopen(tester);
    await tester.ownerSignsIn(control);
    await tester.ownerApproves(control, captainName);
  }, skip: skip != null, timeout: long);

  testWidgets('the wallet, its history and the settlements say plainly what is not there yet', (tester) async {
    await reopen(tester, c: 9);
    await answers(tester, captain, 'GET', '/wallet');
    await tester.settled([captain]);
    // Withdrawing is not offered in this release: the app says so and sends nothing.
    await tester.touch(captain, 'captain-09-fig-19:2156');
    await tester.seeRefused(captain, 'هذه العملية المالية غير متاحة بعد');
    expect(captain.seen.where((e) => e.path.contains('withdrawals')), isEmpty);
    expect(captain.open.last, 9);

    await tester.touch(captain, 'captain-09-fig-32:2706');
    await tester.seeScreen(captain, 48);
    await answers(tester, captain, 'GET', '/wallet/entries');
    await tester.see(captain, captain.text('لا توجد حركات'));
    await tester.touch(captain, 'captain-48-fig-32:2800');
    await tester.seeScreen(captain, 9);

    // No cash trip yet, so no commission to show.
    await tester.touch(captain, 'captain-09-fig-19:2162');
    await tester.seeRefused(captain, 'لا توجد عمولات مستحقة بعد');
    expect(captain.open.last, 9);
    await tester.touch(captain, 'captain-09-fig-19:2158');
    await tester.seeScreen(captain, 14);
    await answers(tester, captain, 'GET', '/settlements');
    await tester.see(captain, captain.text('لا توجد تسويات بعد'));
    await tester.touch(captain, 'captain-14-fig-19:2174');
    await tester.seeRefused(captain, 'لا توجد عمولات مستحقة بعد');
    expect(captain.open.last, 14);
  }, skip: skip != null, timeout: long);

  testWidgets('a captain reads his performance, incentives, trips and ratings before the first trip', (tester) async {
    await reopen(tester, c: 11);
    await answers(tester, captain, 'GET', '/captains/me/performance');
    await tester.touch(captain, 'captain-11-local-2-13-20-705');
    await tester.seeScreen(captain, 13);
    await answers(tester, captain, 'GET', '/incentives');
    await tester.touch(captain, 'captain-13-fig-19:2491');
    await tester.seeScreen(captain, 11);
    await tester.touch(captain, 'captain-11-fig-32:2714');
    await tester.seeScreen(captain, 50);
    await answers(tester, captain, 'GET', '/captains/me/ratings');

    await reopen(tester, c: 12);
    await answers(tester, captain, 'GET', '/trips');
    await tester.see(captain, captain.text('لا توجد رحلات'));
    // An empty row opens nothing.
    expect(captain.key('captain-12-fig-19:2164').evaluate(), isEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('a captain asks support: an empty ticket and an empty reply are refused, a full one arrives', (tester) async {
    await reopen(tester, c: 17);
    // No ticket yet: the list says so.
    await tester.touch(captain, 'captain-17-fig-19:2186');
    await answers(tester, captain, 'GET', '/tickets');
    await tester.seeRefused(captain, 'لا توجد تذاكر بعد');
    await tester.touch(captain, 'captain-17-fig-19:2188');
    await answers(tester, captain, 'GET', '/support/contact');
    await tester.see(captain, captain.text('الاتصال بالدعم'));
    await tester.touchOn(captain, captain.text('إغلاق'));

    await tester.touch(captain, 'captain-17-fig-19:2184');
    await tester.seeScreen(captain, 27);
    await tester.touch(captain, 'captain-27-fig-19:2198');
    await tester.seeRefused(captain, 'اختر الموضوع واكتب التفاصيل');
    expect(captain.seen.where((e) => e.method == 'POST' && e.path.endsWith('/tickets')), isEmpty);
    await tester.touch(captain, 'support-category');
    await tester.touchOn(captain, captain.text('مشكلة في الدفع'));
    await describe(tester, captain, 'العمولة لا تظهر');
    await photo(tester, captain, 'support-image');
    await tester.touch(captain, 'captain-27-fig-19:2198');
    await tester.seeScreen(captain, 35, within: const Duration(seconds: 60));
    await tester.see(captain, captain.text('بانتظار رد الدعم'));

    // The photo sent with the ticket opens from the conversation.
    await tester.touch(captain, 'support-conversation');
    final file = find.byWidgetPredicate((w) => w.key is ValueKey<String> && (w.key! as ValueKey<String>).value.startsWith('ticket-file-'));
    await tester.see(captain, file);
    await tester.touchOn(captain, file.first);
    await tester.until(() => captain.seen.any((e) => e.method == 'GET' && e.path.contains('/attachments/') && e.status < 300),
        'the photo', on: captain);
    // Closes the photo, then the conversation, as a finger does outside them.
    for (var i = 0; i < 2; i++) {
      await tester.tapAt(tester.getTopLeft(captain.screen(35)) + const Offset(10, 10));
      await tester.pump(const Duration(milliseconds: 500));
    }

    await tester.touch(captain, 'captain-35-fig-32:2722');
    await tester.seeScreen(captain, 46);
    await tester.touch(captain, 'captain-46-fig-32:2754');
    await tester.seeRefused(captain, 'اكتب ردك أولًا');
    expect(captain.seen.where((e) => e.method == 'POST' && e.path.endsWith('/messages')), isEmpty);
    await describe(tester, captain, 'أرفقت صورة الشاشة');
    await tester.touch(captain, 'captain-46-fig-32:2754');
    await tester.seeScreen(captain, 35, within: const Duration(seconds: 60));
    await answers(tester, captain, 'POST', '/messages');
  }, skip: skip != null, timeout: long);

  testWidgets('a captain without a trip cannot share one, reports an accident, and changes his settings', (tester) async {
    await reopen(tester, c: 15);
    await tester.touch(captain, 'captain-15-fig-32:2710');
    await tester.seeScreen(captain, 45);
    await answers(tester, captain, 'GET', '/me');
    await tester.write(captain, 'email', 'بلا عنوان');
    await tester.touch(captain, 'captain-45-fig-32:2752');
    await tester.seeRefused(captain, 'أدخل بريدًا صحيحًا');
    expect(captain.seen.where((e) => e.method == 'PATCH' || e.method == 'PUT' && e.path.endsWith('/me')), isEmpty);

    await reopen(tester, c: 15);
    await tester.touch(captain, 'captain-15-fig-19:2150');
    await tester.seeScreen(captain, 18);
    await tester.touch(captain, 'safety-share');
    await tester.seeRefused(captain, 'لا توجد رحلة جارية لمشاركتها');
    expect(captain.seen.where((e) => e.path.endsWith('/share')), isEmpty);
    await tester.touch(captain, 'safety-accident');
    await tester.see(captain, captain.key('change-value'));
    await tester.enterText(captain.key('change-value'), 'اصطدام خفيف عند جولة كنتاكي');
    await tester.touch(captain, 'change-next');
    await answers(tester, captain, 'POST', '/incidents');
    await tester.see(captain, captain.containing('إلى فريق السلامة'));

    await reopen(tester, c: 20);
    await answers(tester, captain, 'GET', '/me/preferences');
    await tester.settled([captain]);
    await tester.touch(captain, 'design-push');
    await answers(tester, captain, 'PUT', '/me/preferences');
    await tester.see(captain, captain.containing('أُوقفت الإشعارات'));

    await reopen(tester, c: 19);
    await answers(tester, captain, 'GET', '/notifications');
    await reopen(tester, c: 22);
    await tester.see(captain, captain.screen(22));
    await reopen(tester, c: 42);
    await tester.see(captain, captain.screen(42));

    // Homeward needs a place, and an expense a category.
    await reopen(tester, c: 29);
    await tester.settled([captain]);
    await tester.touch(captain, 'captain-29-fig-32:2764');
    await tester.seeRefused(captain, 'اختر وجهتك أولًا');
    expect(captain.seen.where((e) => e.path.contains('homeward')), isEmpty);
    await reopen(tester, c: 33);
    await tester.write(captain, 'expense-amount', '700');
    await tester.touch(captain, 'captain-33-local-2-49-20-754');
    await tester.seeRefused(captain, 'اختر فئة المصروف');
    expect(captain.seen.where((e) => e.method == 'POST' && e.path.contains('expenses')), isEmpty);
  }, skip: skip != null, timeout: long);

  testWidgets('with no offer, a captain reads his earnings; an offer the rider cancelled cannot be taken, and a refusal needs a reason', (tester) async {
    await reopen(tester, c: 53);
    await tester.captainGoesOnline(captain);
    // No rider is looking for a captain: nothing to open.
    await tester.touch(captain, 'captain-01-local-5-2-125-144');
    await tester.until(() => captain.containing('لا توجد عروض').evaluate().isNotEmpty ||
        captain.containing('تحقق من العروض مجددًا').evaluate().isNotEmpty, 'the app to say there is no offer', on: captain);
    tester.refusedHere(captain, 'no offer to open');
    expect(captain.open.last, 1);

    await tester.touch(captain, 'captain-01-fig-19:2116');
    await tester.seeScreen(captain, 8);
    await answers(tester, captain, 'GET', '/earnings');
    await tester.see(captain, captain.text('0 ر.ي'));
    await tester.touch(captain, 'captain-08-fig-19:2483');
    await tester.seeScreen(captain, 1);

    // The demand map reports where the captain is while it is open.
    await reopen(tester, c: 10);
    await answers(tester, captain, 'GET', '/demand-map');
    await tester.see(captain, captain.containing('طلب'));
    // The busiest zone opens in the maps app; the captain stays on the demand map.
    await tester.touch(captain, 'captain-10-fig-32:2766');
    await tester.settled([captain]);
    expect(captain.open.last, 10);
    expect(captain.containing('لا توجد منطقة').evaluate(), isEmpty);

    await reopen(tester, r: 2, c: 1);
    await tester.riderBooks(rider, newName: riderNamed ? null : riderName);
    riderNamed = true;
    await tester.seeScreen(captain, 2);
    // The rider changes their mind while the offer is on the captain's phone, which has not heard of it yet.
    captain.hearsNothingOf = '/offers';
    await tester.touch(rider, 'rider-32-fig-19:2078');
    await tester.seeScreen(rider, 38);
    await tester.touch(rider, 'design-field-cancellation-reason');
    await tester.touchOn(rider, rider.text('تغيّرت خطتي'));
    await tester.touch(rider, 'rider-38-fig-32:2562');
    await tester.seeScreen(rider, 50);

    await tester.touch(captain, 'captain-02-fig-32:2696');
    await tester.seeScreen(captain, 52);
    await tester.touch(captain, 'captain-52-fig-32:2762');
    await tester.seeRefused(captain, 'اختر سبب الرفض');
    expect(captain.seen.where((e) => e.path.contains('/reject')), isEmpty);
    await tester.touch(captain, 'captain-52-fig-32:2808');
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await answers(tester, captain, 'POST', '/accept', ok: false);
    captain.hearsNothingOf = null;
    await tester.seeScreen(captain, 38);
    final back = captain.seen.length;
    await tester.touch(captain, 'captain-38-fig-32:2732');
    await tester.seeScreen(captain, 1);
    // Back on the map, the captain's offers are read again.
    await tester.until(() => captain.seen.skip(back).any((e) => e.method == 'GET' && e.path.contains('/offers') && e.status < 300),
        'the offers read again', on: captain);
  }, skip: skip != null, timeout: long);

  testWidgets('arriving far from the rider and reporting a no-show too early are refused; after the wait it ends without a fee',
      (tester) async {
    await reopen(tester, r: 2, c: 1);
    await tester.see(captain, captain.text('أنت متصل'));
    await tester.drives(captain, Gps.babYemen);
    await tester.riderBooks(rider, newName: riderNamed ? null : riderName);
    riderNamed = true;
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await tester.seeScreen(captain, 3);
    // A kilometre away from the rider, the server does not accept the arrival.
    await tester.touch(captain, 'captain-03-fig-19:2132');
    await answers(tester, captain, 'POST', '/actions', ok: false);
    await tester.settled([captain]);
    expect(captain.open.last, 3);
    await tester.drives(captain, Gps.tahrir);
    await tester.touch(captain, 'captain-03-fig-19:2132');
    await tester.seeScreen(captain, 4);

    await tester.touch(captain, 'captain-04-fig-32:2698');
    await tester.seeScreen(captain, 31);
    final refusedBefore = captain.seen.where((e) => e.path.endsWith('/actions') && e.status >= 400).length;
    await tester.touch(captain, 'captain-31-fig-32:2700');
    await tester.until(() => captain.seen.where((e) => e.path.endsWith('/actions') && e.status >= 400).length > refusedBefore,
        'the early no-show refused', on: captain);
    expect(captain.seen.lastWhere((e) => e.path.endsWith('/actions')).body, contains('state_conflict'));
    await tester.settled([captain]);
    // The trip is still waiting for the rider.
    expect(captain.open.last, anyOf(4, 31));

    // Five minutes pass at the pickup point.
    await tester.passes(const Duration(minutes: 5, seconds: 10));
    await tester.pump(const Duration(seconds: 6));
    if (captain.open.last == 4) {
      await tester.touch(captain, 'captain-04-fig-32:2698');
      await tester.seeScreen(captain, 31);
    }
    await tester.touch(captain, 'captain-31-fig-32:2700');
    await tester.seeScreen(captain, 1, within: const Duration(seconds: 40));
    expect(captain.seen.last.status, lessThan(400));
    await tester.see(captain, captain.containing('دون رسوم'));
  }, skip: skip != null, timeout: long);

  testWidgets('the trip the rider never came to is in the captain\'s trips, without a commission, and can be reported',
      (tester) async {
    await reopen(tester, c: 12);
    await answers(tester, captain, 'GET', '/trips');
    await tester.settled([captain]);
    expect(captain.text('لا توجد رحلات').evaluate(), isEmpty);
    await tester.see(captain, captain.key('captain-12-fig-19:2164'));
    await tester.touch(captain, 'captain-12-fig-19:2164');
    await tester.seeScreen(captain, 30);
    await answers(tester, captain, 'GET', '/trips/');
    await tester.settled([captain]);
    expect(captain.text('الرحلة غير متاحة').evaluate(), isEmpty);
    // A trip that ended without a ride carries no commission: a dash, not "unavailable".
    await tester.see(captain, captain.text('—'));
    expect(captain.text('غير متاح').evaluate(), isEmpty);
    await tester.touch(captain, 'captain-30-fig-19:2206');
    await tester.seeScreen(captain, 27);
    // The report already has its subject, a trip, and still needs its details.
    await tester.touch(captain, 'captain-27-fig-19:2198');
    await tester.seeRefused(captain, 'اكتب تفاصيل المشكلة');
    await tester.touch(captain, 'captain-27-fig-19:2519');
    await tester.seeScreen(captain, 30);
  }, skip: skip != null, timeout: long);

  testWidgets('a new captain mistypes the code, then leaves each joining page incomplete and is told what is missing',
      (tester) async {
    final joiner = Phone('captain');
    await tester.show([joiner]);
    final number = newNumber();
    await tester.write(joiner, 'phone', number);
    await tester.touch(joiner, 'captain-44-fig-32:2750');
    await tester.until(() => joiner.deps.auth.challenge != null, 'the sign-in code', on: joiner);
    final code = await Live.server.smsCode('+967$number');
    // A wrong code is refused by the server, and the captain stays on the sign-in page.
    await tester.write(joiner, 'otp', code == '135790' ? '246801' : '135790');
    await tester.touch(joiner, 'captain-44-fig-32:2750');
    await answers(tester, joiner, 'POST', '/verify', ok: false);
    await tester.settled([joiner]);
    expect(joiner.open.last, 44, reason: joiner.shown);
    expect(joiner.session, isNull);
    await tester.write(joiner, 'otp', code);
    await tester.touch(joiner, 'captain-44-fig-32:2750');
    await tester.seeScreen(joiner, 23);

    // Without a name nothing is registered.
    await tester.touch(joiner, 'captain-23-fig-19:2190');
    await tester.seeRefused(joiner, 'اكتب اسمك الكامل كما في الهوية');
    expect(joiner.seen.where((e) => e.method == 'POST' && e.path.endsWith('/captains')), isEmpty);
    await tester.write(joiner, 'captain-join-name', 'كابتن ناقص');
    await tester.touch(joiner, 'captain-23-fig-19:2190');
    await tester.seeScreen(joiner, 24);

    // Identity without its number and photos is not sent.
    await tester.touch(joiner, 'captain-24-fig-19:2192');
    await tester.seeRefused(joiner, 'اكتب الرقم الوطني وأرفق صورتي الهوية والرخصة');
    expect(joiner.open.last, 24);
    await tester.write(joiner, 'captain-join-number', digits(11));
    for (final (i, button) in ['captain-24-identity', 'captain-24-license'].indexed) {
      await photo(tester, joiner, button);
      await acceptDate(tester, joiner);
      await tester.until(() => joiner.containing('تم الاختيار').evaluate().length == i + 1, 'the photo', on: joiner);
    }
    await tester.touch(joiner, 'captain-24-fig-19:2192');
    await tester.seeScreen(joiner, 25, within: const Duration(seconds: 60));

    // A vehicle without make, model, plate and year is not saved.
    await tester.touch(joiner, 'captain-25-fig-32:2716');
    await tester.seeRefused(joiner, 'اكتب بيانات المركبة أولًا');
    expect(joiner.seen.where((e) => e.method == 'PUT' && e.path.contains('vehicle')), isEmpty);
    await tester.pumpWidget(const SizedBox());
    joiner.dispose();
  }, skip: skip != null, timeout: long);
  testWidgets('a full cash trip: a short start code and a wrong one are refused, the right one starts it, and the fare is collected',
      (tester) async {
    await reopen(tester, r: 2, c: 1);
    await tester.see(captain, captain.text('أنت متصل'));
    await tester.riderBooks(rider, newName: riderNamed ? null : riderName);
    riderNamed = true;
    await tester.seeScreen(captain, 2);
    await tester.touch(captain, 'captain-02-fig-19:2128');
    await tester.seeScreen(captain, 3);
    await tester.drives(captain, Gps.tahrir);
    await tester.touch(captain, 'captain-03-fig-19:2132');
    await tester.seeScreen(captain, 4);
    await tester.touch(captain, 'captain-04-fig-19:2134');
    await tester.seeScreen(captain, 5);
    await tester.seeScreen(rider, 34);
    await tester.touch(rider, 'rider-34-fig-19:2084');
    await tester.seeScreen(rider, 35);
    await tester.until(() => startCode(rider) != null, 'the start code', on: rider);
    final code = startCode(rider)!;

    // Five digits never leave the phone.
    await tester.write(captain, 'trip-start-input', code.substring(1));
    await tester.touch(captain, 'captain-05-fig-19:2136');
    await tester.seeRefused(captain, 'أدخل رمز الرحلة المكوّن من ستة أرقام');
    expect(captain.seen.where((e) => e.path.endsWith('/actions') && e.status >= 400 && e.body.contains('start')), isEmpty);
    // Six wrong digits: the server refuses, and the trip has not started.
    final refusedBefore = captain.seen.where((e) => e.path.endsWith('/actions') && e.status >= 400).length;
    final wrong = code == '111111' ? '222222' : '111111';
    await tester.write(captain, 'trip-start-input', wrong);
    await tester.touch(captain, 'captain-05-fig-19:2136');
    await tester.until(() => captain.seen.where((e) => e.path.endsWith('/actions') && e.status >= 400).length > refusedBefore,
        'the wrong start code refused', on: captain);
    final refusal = captain.seen.lastWhere((e) => e.path.endsWith('/actions'));
    expect(refusal.status, inInclusiveRange(400, 499), reason: refusal.body);
    await tester.settled([captain]);
    expect(captain.open.last, 5);
    expect(rider.open.last, 35);

    await tester.write(captain, 'trip-start-input', code);
    await tester.touch(captain, 'captain-05-fig-19:2136');
    await tester.seeScreen(captain, 6);
    expect(captain.seen.lastWhere((e) => e.path.endsWith('/actions')).status, lessThan(300));
    await tester.drives(captain, Gps.babYemen);
    await tester.touch(captain, 'captain-06-fig-19:2138');
    await tester.seeScreen(captain, 7);
    await answers(tester, captain, 'GET', '/financial-summary');
    await tester.settled([captain]);
    await tester.touch(captain, 'captain-07-fig-19:2140');
    await tester.seeScreen(captain, 28);
    await answers(tester, captain, 'POST', '/cash');
    await tester.touch(captain, 'rating-star-5');
    await tester.touch(captain, 'captain-28-fig-19:2142');
    await tester.seeScreen(captain, 1);
    await answers(tester, captain, 'POST', '/rating');
    await tester.seeScreen(rider, 9);
  }, skip: skip != null, timeout: long);

  testWidgets('a captain takes a break and comes back to work', (tester) async {
    await reopen(tester, c: 1);
    await tester.see(captain, captain.text('أنت متصل'));
    await tester.settled([captain]);
    await tester.touch(captain, 'captain-01-fig-19:2118');
    await tester.seeScreen(captain, 21);
    await answers(tester, captain, 'PUT', '/availability');
    await tester.settled([captain]);
    await tester.touch(captain, 'captain-21-fig-32:2692');
    await tester.seeScreen(captain, 47);
    await tester.touch(captain, 'captain-47-fig-32:2756');
    await tester.seeScreen(captain, 43);
    await answers(tester, captain, 'PUT', '/availability');
    await tester.touch(captain, 'captain-43-fig-32:2748');
    await tester.seeScreen(captain, 1);
    await tester.see(captain, captain.text('أنت متصل'));
  }, skip: skip != null, timeout: long);
  testWidgets('after the trip: the trip and its commission are listed, an expense is saved, the profile and the way home are set',
      (tester) async {
    await reopen(tester, c: 12);
    await answers(tester, captain, 'GET', '/trips');
    await tester.see(captain, captain.key('captain-12-fig-19:2166'));
    await tester.touch(captain, 'captain-12-fig-19:2164');
    await tester.seeScreen(captain, 30);
    await answers(tester, captain, 'GET', '/financial-summary');
    await tester.settled([captain]);
    expect(captain.text('الرحلة غير متاحة').evaluate(), isEmpty);

    // The way home, once a place is chosen, then off again.
    await reopen(tester, c: 29);
    await tester.settled([captain]);
    await tester.touch(captain, 'homeward-place');
    await tester.see(captain, captain.key('change-value'));
    await tester.enterText(captain.key('change-value'), 'باب اليمن');
    await tester.touch(captain, 'change-next');
    await tester.choose(captain, 'باب اليمن');
    await tester.touch(captain, 'captain-29-fig-32:2764');
    await tester.until(() => captain.seen.any((e) => e.method != 'GET' && e.path.contains('homeward') && e.status < 300),
        'the way home accepted', on: captain);
    await tester.seeScreen(captain, 1);
    await reopen(tester, c: 29);
    await tester.settled([captain]);
    final puts = captain.seen.where((e) => e.path.contains('homeward')).length;
    await tester.touch(captain, 'captain-29-fig-32:2764');
    await tester.until(() => captain.seen.where((e) => e.path.contains('homeward') && e.status < 300).length > puts,
        'the way home turned off', on: captain);
    await tester.see(captain, captain.containing('توقف وضع العودة'));

    // The week closes: the cash commission is settled, and the settlement opens.
    final made = await tester.passes(const Duration(days: 8));
    expect(made.settlements, greaterThan(0));
    await reopen(tester, c: 14);
    await answers(tester, captain, 'GET', '/settlements');
    await tester.settled([captain]);
    expect(captain.text('لا توجد تسويات بعد').evaluate(), isEmpty, reason: captain.shown);
    await tester.touch(captain, 'captain-14-fig-19:2170');
    await tester.seeScreen(captain, 32);
    await answers(tester, captain, 'GET', '/settlements/');
    await tester.touch(captain, 'captain-32-fig-32:2720');
    await tester.seeScreen(captain, 48);

    // An expense with too large an amount is refused, a right one is saved and listed.
    await reopen(tester, c: 33);
    await tester.settled([captain]);
    await tester.touch(captain, 'expense-category');
    await tester.touchOn(captain, captain.text('الوقود'));
    await tester.write(captain, 'expense-amount', '20000000');
    await tester.touch(captain, 'captain-33-local-2-49-20-754');
    await tester.seeRefused(captain, 'المبلغ أكبر من المسموح');
    expect(captain.seen.where((e) => e.method == 'POST' && e.path.contains('expenses')), isEmpty);
    await tester.write(captain, 'expense-amount', '3500');
    await tester.touch(captain, 'captain-33-local-2-49-20-754');
    await answers(tester, captain, 'POST', '/expenses');
    await tester.seeScreen(captain, 49);
    await tester.see(captain, captain.containing('الوقود'));
    await tester.touch(captain, 'captain-49-fig-32:2758');
    await tester.seeScreen(captain, 33);

    // A right email is kept.
    await reopen(tester, c: 15);
    await tester.touch(captain, 'captain-15-fig-32:2710');
    await tester.seeScreen(captain, 45);
    await answers(tester, captain, 'GET', '/me');
    await tester.settled([captain]);
    await tester.write(captain, 'email', 'captain${digits(5)}@live.test');
    await tester.touch(captain, 'captain-45-fig-32:2752');
    await tester.seeScreen(captain, 15);
    expect(captain.seen.where((e) => (e.method == 'PATCH' || e.method == 'PUT') && e.path.endsWith('/me') && e.status < 300),
        isNotEmpty);

  }, skip: skip != null, timeout: long);
}
