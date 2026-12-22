import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_app/src/shared/arabic_count.dart';
import 'package:nuqla_app/src/shared/change_confirmation.dart';
import 'package:nuqla_app/src/shared/copy_text.dart';
import 'package:nuqla_app/src/shared/numbers.dart';
import 'package:nuqla_app/src/shared/person_details.dart';
import 'package:nuqla_app/src/shared/phone_number.dart';
import 'package:nuqla_app/src/shell/screen_fields.dart';
import 'package:nuqla_app/src/staff/audit_log_controller.dart';
import 'package:nuqla_app/src/trips/trip_text.dart';
import 'package:nuqla_core/nuqla_core.dart';

void main() {
  test('Arabic and Persian digits are read as numbers', () {
    expect(latinDigits('٠١٢٣٤٥٦٧٨٩ ۰۹'), '0123456789 09');
    expect(scaledNumber('٥٠٫٥', 2), 5050);
  });

  test('a Yemeni number is accepted in every usual form', () {
    for (final typed in ['701234567', '٧٠١٢٣٤٥٦٧', '+967701234567', '00967701234567', '967 701-234-567']) {
      expect(yemenPhone(typed), '+967701234567', reason: typed);
    }
    for (final typed in ['', '12345', '70123456', '7012345678', '601234567', 'abc']) {
      expect(yemenPhone(typed), isNull, reason: typed);
    }
  });

  test('a name needs a letter and an email a domain', () {
    expect(['علي', 'Li', 'علي 2'].every(isPersonName), isTrue);
    expect(['', 'ع', '123', '--'].any(isPersonName), isFalse);
    expect(isEmailAddress('name@example.com'), isTrue);
    expect(['', 'name', 'name@', 'name@host', 'a b@example.com', 'a@b..com'].any(isEmailAddress), isFalse);
  });

  test('counted things follow Arabic grammar', () {
    expect([for (final n in [0, 1, 2, 3, 10, 11, 25, 100, 102, 105, 120, 1500]) countedText(n, 'يوم')], [
      'لا أيام', 'يوم واحد', 'يومان', '3 أيام', '10 أيام', '11 يومًا', '25 يومًا', '100 يوم', '102 يوم', '105 أيام',
      '120 يومًا', '1500 يوم',
    ]);
    expect(countedText(3, '%'), '3 %');
    expect([for (final n in [0, 1, 2, 3, 11]) minutesText(n)],
        ['أقل من دقيقة', 'دقيقة', 'دقيقتان', '3 دقائق', '11 دقيقة']);
    expect([kilometersText(330), kilometersText(1900)], ['330 م', '1.9 كم']);
  });

  test('the audit log speaks of codes in words and hides internal ids', () {
    expect(auditAction('settlement.collect'), 'تسجيل سداد عمولة');
    expect(auditValue('settlement.collect', 'approved'), 'معتمدة');
    expect(auditValue('settlement.collect', 'paid • transfer • HW-1234'), 'مسددة • حوالة • HW-1234');
    expect(auditValue('staff.update', 'هدى علي | موظف الدعم | 3c9b7c0e-5a0d-4c53-9a51-8f2d8c0e7a11 | suspended'),
        'هدى علي • موظف الدعم • معلّق');
    expect(auditValue('document.reject', 'vehicle_insurance: unclear_photo',
        const {'vehicle_insurance': 'التأمين', 'unclear_photo': 'الصورة غير واضحة'}), 'التأمين: الصورة غير واضحة');
    expect(auditValue('trip.complete_at_estimate', 'rider_confirmed:98851'), 'rider_confirmed • 988.51 ر.ي');
    expect(auditValue('incident.resolve', 'S-5 • مغلق • 10:30'), 'S-5 • مغلق • 10:30');
  });

  testWidgets('number fields turn Arabic digits into 0 to 9, and a phone keeps its plus in front', (tester) async {
    final fields = ScreenFields(blocked: () => false);
    addTearDown(fields.dispose);
    const original = Text('x', textDirection: TextDirection.rtl);
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: Column(children: [
      fields.input('phone', original, keyboard: TextInputType.phone),
      fields.input('note', original),
    ]))));
    await tester.enterText(find.byKey(const ValueKey('design-field-phone')), '+٩٦٧٧٠١');
    await tester.enterText(find.byKey(const ValueKey('design-field-note')), 'بعد ٥ دقائق');
    expect(fields.controller('phone').text, '+967701');
    expect(fields.controller('note').text, 'بعد ٥ دقائق');
    expect(tester.widget<TextField>(find.byKey(const ValueKey('design-field-phone'))).textDirection, TextDirection.ltr);
  });

  testWidgets('a code question shows why the last answer was refused', (tester) async {
    String? answer;
    await tester.pumpWidget(MaterialApp(home: Builder(builder: (c) => TextButton(
      onPressed: () async => answer = await askForValue(c, 'الرمز', '', code: true, error: 'رمز غير صحيح'),
      child: const Text('ask'),
    ))));
    await tester.tap(find.text('ask'));
    await tester.pumpAndSettle();
    expect(find.text('رمز غير صحيح'), findsOneWidget);
    await tester.enterText(find.byKey(const ValueKey('change-value')), '١٢٣٤٥٦');
    await tester.tap(find.byKey(const ValueKey('change-next')));
    await tester.pumpAndSettle();
    expect(answer, '123456');
  });

  testWidgets('a notice lets presses through to the button under it', (tester) async {
    var pressed = 0;
    final messenger = GlobalKey<ScaffoldMessengerState>();
    await tester.pumpWidget(MaterialApp(scaffoldMessengerKey: messenger, home: Scaffold(body: SizedBox.expand(
      child: GestureDetector(behavior: HitTestBehavior.opaque, onTap: () => pressed++),
    ))));
    messenger.currentState!.showSnackBar(NoticeBar(text: 'رسالة'));
    await tester.pumpAndSettle();
    await tester.tapAt(tester.getCenter(find.text('رسالة')));
    expect(pressed, 1);
  });

  testWidgets('a clipboard the device refuses is reported, not thrown', (tester) async {
    final messenger = tester.binding.defaultBinaryMessenger;
    messenger.setMockMethodCallHandler(SystemChannels.platform, (call) async {
      if (call.method == 'Clipboard.setData') throw PlatformException(code: 'denied');
      return null;
    });
    addTearDown(() => messenger.setMockMethodCallHandler(SystemChannels.platform, null));
    expect(await copyText('https://example.com'), isFalse);
  });
}
