import 'package:flutter_test/flutter_test.dart';

import 'support/journeys.dart';
import 'support/live.dart';

/// Three people at once: what one does reaches the open apps of the others by itself. No app is closed
/// or opened again here, and nobody presses anything to see the news.
/// Each test continues where the one before it stopped.
void main() {
  LiveBinding.start();
  setUpAll(loadFonts);

  var rider = Phone.none, captain = Phone.none, control = Phone.none;
  var riderNumber = '';
  const captainName = 'كابتن المعية';
  final skip = Live.skip;
  const long = Timeout(Duration(minutes: 8));

  setUp(() {
    if (skip == null && rider == Phone.none) {
      (rider, captain, control) = (Phone('rider'), Phone('captain'), Phone('control'));
    }
  });

  /// The three apps stay on the table from one test to the next, on their first page.
  Future<void> table(WidgetTester tester) async {
    final old = [rider, captain, control];
    if (rider.session != null || captain.session != null) {
      (rider, captain, control) = (Phone('rider', again: rider), Phone('captain', again: captain), Phone('control', again: control));
    }
    await tester.show([rider, captain, control]);
    for (final p in old) {
      if (p != rider && p != captain && p != control) p.dispose();
    }
  }

  /// Types into the sheet or dialog that asks for a longer text.
  Future<void> says(WidgetTester tester, Phone phone, String text) async {
    await tester.see(phone, phone.key('support-message-text'));
    await tester.enterText(phone.key('support-message-text'), text);
    await tester.pump();
    await tester.touch(phone, 'support-message-save');
  }

  testWidgets('a refused paper opens on the waiting phone, its new photo reaches staff, and the approval is heard', (tester) async {
    await table(tester);
    riderNumber = await tester.riderSignsIn(rider);
    await tester.captainJoins(captain, name: captainName);
    await tester.seeScreen(captain, 36);
    await tester.ownerSignsIn(control);

    // Staff have the list of requests open when they start, and refuse the paper that was sent last.
    await tester.touch(control, 'control-01-fig-19:2431');
    await tester.touch(control, 'control-26-fig-19:2368');
    await tester.touch(control, 'control-06-fig-32:2822');
    await tester.see(control, control.text(captainName));
    await tester.touch(control, 'control-68-fig-32:2948');
    await tester.seeScreen(control, 8);
    for (var row = 0; ; row++) {
      if (row == 3) {
        await tester.swipeUp(control);
        await tester.until(() => control.key('control-08-document-1').evaluate().isEmpty, 'the second page', on: control);
        row = 0;
      }
      final last = control.containing('تأمين المركبة').evaluate().isNotEmpty || control.key('control-08-document-1').evaluate().isEmpty;
      await tester.touch(control, 'control-08-document-$row');
      await tester.see(control, control.key('document-file-viewer'));
      await tester.touchOn(control, control.text('إغلاق'));
      if (last) break;
    }
    await tester.touch(control, 'control-08-fig-32:2826');
    await tester.seeScreen(control, 57);
    await tester.touch(control, 'design-field-document-reason');
    await tester.touchOn(control, control.text('الصورة غير واضحة'));
    await tester.write(control, 'control-document-instructions', 'أعد التصوير في ضوء النهار');
    await tester.touch(control, 'control-57-fig-32:2918');
    await tester.seeScreen(control, 49);

    // The captain has pressed nothing: the page of the waiting paper became the page of the refused one.
    await tester.seeScreen(captain, 37, within: const Duration(seconds: 15));
    await tester.see(captain, captain.containing('أعد التصوير في ضوء النهار'));
    await tester.see(captain, captain.containing('وثيقة تحتاج إلى تحديث'), within: const Duration(seconds: 15));
    // Staff are back on the same captain's papers when the new photo comes.
    await tester.touch(control, 'control-49-fig-32:2974');
    await tester.seeScreen(control, 8);
    await tester.touch(captain, 'captain-37-fig-32:2728');
    await tester.seeScreen(captain, 34);
    await tester.touch(captain, 'captain-34-expiry');
    await tester.accepts(captain);
    await tester.touch(captain, 'captain-34-image');
    await tester.touch(captain, 'document-image-gallery');
    await tester.see(captain, captain.text('تم اختيار الصورة'));
    await tester.touch(captain, 'captain-34-fig-19:2200');
    await tester.seeScreen(captain, 36, within: const Duration(seconds: 60));
    final sent = control.seen.length;
    await tester.until(() => control.seen.skip(sent).any((e) => e.path.endsWith('/documents') && e.status == 200), 'the papers to be read again', on: control);
    await tester.touch(control, 'control-08-document-all');
    await tester.see(control, control.key('document-file-viewer'));
    await tester.settled([control]);
    await tester.touchOn(control, control.text('إغلاق'));
    await tester.touch(control, 'control-08-fig-32:2828');
    await tester.seeScreen(control, 49, within: const Duration(seconds: 40));

    // The open phone says that the account is approved, and the captain goes to work without opening it again.
    await tester.hears(captain, 'تم اعتماد حسابك');
    await tester.opens(captain, 53);
    await tester.captainGoesOnline(captain);
  }, skip: skip != null, timeout: long);

  testWidgets('a ticket, its answers and its closing pass between two open phones', (tester) async {
    await tester.show([rider, captain, control]);
    await tester.opens(control, 19);
    await tester.see(control, control.text('لا توجد تذاكر'));
    await tester.opens(rider, 41);
    await tester.touch(rider, 'rider-41-fig-32:2608');
    await tester.seeScreen(rider, 54);
    await tester.touch(rider, 'support-category');
    await tester.touchOn(rider, rider.text('مشكلة في الحساب'));
    await tester.touch(rider, 'support-message');
    await says(tester, rider, 'لا يصلني رمز الدخول');
    await tester.touch(rider, 'rider-54-fig-32:2598');
    await tester.seeScreen(rider, 59);
    await tester.touch(rider, 'support-row-0');
    await tester.see(rider, rider.text('لا يصلني رمز الدخول'));

    // The list in the control room grows by itself.
    await tester.see(control, control.containing('بانتظار الرد'), within: const Duration(seconds: 15));
    await tester.touch(control, 'control-19-fig-19:2318');
    await tester.seeScreen(control, 41);
    await tester.touch(control, 'control-41-fig-32:2966');
    await tester.seeScreen(control, 64);
    await tester.touch(control, 'support-message');
    await says(tester, control, 'أرسلنا لك رمزًا جديدًا');
    await tester.touch(control, 'control-64-fig-32:2932');
    await tester.seeScreen(control, 41);

    // The rider still looks at the conversation; the answer appears in it, and the reply goes back.
    await tester.see(rider, rider.text('أرسلنا لك رمزًا جديدًا'), within: const Duration(seconds: 15));
    await tester.enterText(rider.key('ticket-reply'), 'وصل، شكرًا');
    await tester.touch(rider, 'ticket-send');
    await tester.see(control, control.text('وصل، شكرًا'), within: const Duration(seconds: 15));

    await tester.touch(control, 'control-41-fig-32:2966');
    await tester.seeScreen(control, 64);
    await tester.touch(control, 'support-status');
    await tester.touchOn(control, control.text('إغلاق التذكرة'));
    await tester.touch(control, 'support-message');
    await says(tester, control, 'سعداء بخدمتك');
    await tester.touch(control, 'control-64-fig-32:2932');
    await tester.seeScreen(control, 41);
    await tester.see(rider, rider.containing('التذكرة مغلقة'), within: const Duration(seconds: 15));
  }, skip: skip != null, timeout: long);

  testWidgets('a notice sent to everyone is said on the open phones and waits in the inbox', (tester) async {
    await tester.show([rider, captain, control]);
    await tester.opens(captain, 19);
    await tester.settled([rider, captain], quiet: const Duration(seconds: 1));
    await tester.opens(control, 26);
    await tester.touch(control, 'control-26-fig-32:2814');
    await tester.seeScreen(control, 60);
    await tester.touch(control, 'notice-audience');
    await tester.touchOn(control, control.text('الجميع'));
    await tester.touch(control, 'notice-city');
    await tester.touchOn(control, control.text('كل المدن'));
    await tester.write(control, 'notice-title', 'إغلاق طريق المطار');
    await tester.touch(control, 'notice-body');
    await tester.see(control, control.key('change-value'));
    await tester.enterText(control.key('change-value'), 'استخدموا الطريق الشمالي');
    await tester.touch(control, 'change-next');
    await tester.touch(control, 'control-60-fig-32:2924');
    await tester.seeScreen(control, 61);
    await tester.touch(control, 'control-61-fig-32:2926');
    await tester.seeScreen(control, 49);
    await tester.hears(rider, 'إغلاق طريق المطار', within: const Duration(seconds: 40));
    await tester.see(captain, captain.text('إغلاق طريق المطار'), within: const Duration(seconds: 40));
  }, skip: skip != null, timeout: long);

  testWidgets('a suspended customer leaves the open app at once, is told why at the door, and returns when restored', (tester) async {
    await tester.show([rider, captain, control]);
    await tester.opens(control, 9);
    await tester.touch(control, 'control-09-fig-19:2250');
    await tester.seeScreen(control, 10);
    Future<void> decide({required bool suspend}) async {
      await tester.touch(control, 'control-10-fig-19:2262');
      await tester.seeScreen(control, 39);
      if (suspend) {
        await tester.touch(control, 'control-39-reason');
        await tester.touchOn(control, control.text('سلوك غير لائق'));
        await tester.touch(control, 'control-39-period');
        await tester.touchOn(control, control.text('7 أيام'));
      }
      await tester.write(control, 'control-account-notes', 'تجربة المعية');
      await tester.touch(control, 'control-39-local-1-48-20-754');
      await tester.seeScreen(control, 48);
      await tester.touch(control, 'control-48-fig-32:2890');
      await tester.seeScreen(control, 55);
      await tester.touch(control, 'control-55-fig-32:2986');
      await tester.seeScreen(control, 10);
    }

    await decide(suspend: true);
    await tester.see(control, control.containing('موقوف'));
    await tester.seeScreen(rider, 1);
    await tester.see(rider, rider.containing('انتهت جلستك'));
    await tester.touch(rider, 'rider-01-fig-19:1974');
    await tester.write(rider, 'phone', riderNumber);
    await tester.touch(rider, 'rider-11-fig-19:1976');
    await tester.seeScreen(rider, 12);
    await tester.write(rider, 'otp', await Live.server.smsCode('+967$riderNumber'));
    await tester.touch(rider, 'rider-12-fig-19:1978');
    await tester.see(rider, rider.text('حسابك موقوف'));
    expect(rider.session, isNull);
    await tester.touchOn(rider, rider.text('إغلاق'));

    // Restored, the customer asks for another code once the minute has passed, and is home again.
    await decide(suspend: false);
    await tester.passes(const Duration(minutes: 2));
    // The page counts down once a second.
    await tester.see(rider, rider.text('إعادة إرسال الرمز'));
    final before = rider.seen.length;
    await tester.touch(rider, 'resend-code');
    await tester.until(() => rider.seen.skip(before).any((e) => e.path.endsWith('/auth/otp') && e.status == 200), 'another code', on: rider);
    await tester.write(rider, 'otp', await Live.server.smsCode('+967$riderNumber'));
    await tester.touch(rider, 'rider-12-fig-19:1978');
    await tester.seeScreen(rider, 2);
  }, skip: skip != null, timeout: long);
}
