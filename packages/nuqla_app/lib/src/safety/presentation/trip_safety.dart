import 'package:flutter/material.dart';
import '../../shared/copy_text.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/phone_number.dart';
import '../../shell/screen_shell.dart';
import '../safety_desk.dart';
import 'trip_contact.dart';

/// What riders and captains can both do for their safety during a trip: share
/// it, stop sharing it, ask for help, and report an accident.
final class TripSafety {
  TripSafety(
    this.shell,
    this.desk,
    this.contact, {
    required this.trustedPhone,
    required this.callSupport,
    this.openLink,
  });

  final ScreenShell shell;
  final SafetyDesk desk;
  final TripContact contact;
  final String? Function() trustedPhone;
  final Future<void> Function(BuildContext) callSupport;
  final Future<bool> Function(Uri)? openLink;

  Future<void> share(BuildContext c, {bool trusted = false}) async {
    final trip = contact.running;
    if (trip == null) {
      shell.notice(c, 'لا توجد رحلة جارية لمشاركتها');
      return;
    }
    if (desk.busy) return;
    final shared = desk.linkFor(trip) != null, phone = trustedPhone();
    final way = await chooseFrom(c, 'مشاركة الرحلة', [
      if (openLink != null && !trusted) ('whatsapp', 'واتساب'),
      if (openLink != null && phone != null) ...[
        ('trusted', 'واتساب إلى ${phoneText(phone)}'),
        ('sms', 'رسالة نصية إلى ${phoneText(phone)}'),
      ],
      ('copy', 'نسخ الرابط'),
      if (shared) ('stop', 'إيقاف المشاركة'),
    ]);
    if (way == null || !shell.here(c)) return;
    if (way == 'stop') {
      await stop(c);
      return;
    }
    final link = await desk.share(trip);
    if (!shell.here(c)) return;
    if (link == null) {
      shell.notice(c, desk.error ?? 'تعذرت مشاركة الرحلة');
      return;
    }
    final message = Uri.encodeComponent('تابع رحلتي مباشرة على نقلة: ${link.url}'), number = phone?.replaceAll('+', '');
    final target = switch (way) {
      'whatsapp' => Uri.parse('https://wa.me/?text=$message'),
      'trusted' => Uri.parse('https://wa.me/$number?text=$message'),
      'sms' => Uri.parse('sms:$phone?body=$message'),
      _ => null,
    };
    if (target != null && await openLink!(target)) return;
    final copied = await copyText(link.url);
    if (shell.here(c))
      shell.notice(
        c,
        !copied
            ? 'تعذر نسخ الرابط. اختر واتساب أو رسالة نصية'
            : target == null ? 'نُسخ الرابط. يعمل حتى نهاية الرحلة' : 'تعذر فتح التطبيق، فنسخنا الرابط لتلصقه بنفسك',
      );
  }

  Future<void> stop(BuildContext c) async {
    final trip = contact.running;
    if (trip == null) {
      shell.notice(c, 'لا توجد رحلة جارية');
      return;
    }
    final sure = await confirmChange(
      c,
      'إيقاف المشاركة',
      const ['لن يتمكن من أرسلت إليهم الرابط من متابعة رحلتك.'],
      const [('stop', 'إيقاف')],
    );
    if (sure == null || !shell.here(c)) return;
    final done = await desk.stopSharing(trip);
    if (shell.here(c)) shell.notice(c, done ? 'توقفت مشاركة الرحلة' : desk.error ?? 'تعذر إيقاف المشاركة');
  }

  Future<void> emergency(BuildContext c) async {
    final phone = trustedPhone();
    final choice = await chooseFrom(c, 'الطوارئ', [
      ('sos', 'إرسال بلاغ طوارئ إلى فريق السلامة الآن'),
      ('support', 'الاتصال بفريق الدعم'),
      if (phone != null && contact.dial != null) ('trusted', 'الاتصال بـ ${phoneText(phone)}'),
    ]);
    if (choice == null || !shell.here(c)) return;
    if (choice == 'support') {
      await callSupport(c);
      return;
    }
    if (choice == 'trusted') {
      if (!await contact.dial!(phone!) && shell.here(c))
        shell.notice(c, 'تعذر فتح الاتصال. اطلب الرقم ${phoneText(phone)}');
      return;
    }
    final sent = await desk.report('sos', 'طلب مساعدة عاجلة من التطبيق', contact.running?.id);
    if (!shell.here(c)) return;
    shell.notice(
      c,
      sent == null
          ? '${desk.error ?? 'تعذر إرسال البلاغ'}. اتصل بالدعم الآن'
          : 'وصل بلاغك ${sent.referenceNumber} إلى فريق السلامة',
    );
    await callSupport(c);
  }

  Future<void> accident(BuildContext c) async {
    final text = await askForText(c, 'إبلاغ عن حادث', 'ماذا حدث؟ وأين؟');
    if (text == null || !shell.here(c)) return;
    if (text.trim().isEmpty) {
      shell.notice(c, 'اكتب ما حدث أولًا');
      return;
    }
    final sent = await desk.report('accident', text.trim(), contact.running?.id);
    if (shell.here(c))
      shell.notice(
        c,
        sent == null ? desk.error ?? 'تعذر إرسال البلاغ' : 'وصل بلاغك ${sent.referenceNumber} إلى فريق السلامة',
      );
  }
}
