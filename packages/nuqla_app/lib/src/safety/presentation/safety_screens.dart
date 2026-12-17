import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../safety_desk.dart';
import '../../shared/yemen_time.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/phone_number.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';

/// The original safety screens: rider 33–36, 41 and 57, captain 15 and 18, control 20, 21 and 63.
final class SafetyScreens extends ScreenFeature {
  SafetyScreens(
    this.shell,
    this.desk, {
    required this.trip,
    required this.trustedPhone,
    required this.callSupport,
    this.dial,
    this.openLink,
  });

  final ScreenShell shell;
  final SafetyDesk desk;
  final Trip? Function() trip;
  final String? Function() trustedPhone;
  final Future<void> Function(BuildContext) callSupport;
  final Future<bool> Function(String)? dial;
  final Future<bool> Function(Uri)? openLink;
  static const _running = {'assigned', 'arriving', 'arrived', 'inProgress'};

  Trip? get _trip => _running.contains(trip()?.status) ? trip() : null;

  String text(String key) {
    final incident = desk.incident, summary = desk.summary, waiting = desk.busy ? 'جارٍ التحميل' : 'غير متاح';
    String value(String? Function(Incident) read) => incident == null ? waiting : read(incident) ?? '—';
    return switch (key) {
      'safety-share-status' => switch (trip()?.status) {
        'assigned' || 'arriving' => 'الكابتن في الطريق إليك',
        'arrived' => 'وصل الكابتن',
        'inProgress' => 'الرحلة جارية',
        _ => 'لا توجد رحلة جارية',
      },
      'safety-share-link' =>
        desk.linkFor(trip()) == null
            ? 'ينتهي بانتهاء الرحلة • اضغط لإيقاف المشاركة'
            : 'فعّال حتى ${auditTime(desk.linkFor(trip())!.expiresAt)} • اضغط للإيقاف',
      'safety-share-contact' => trustedPhone() == null ? 'أضف رقم الطوارئ من معلوماتك' : phoneText(trustedPhone()!),
      'safety-count-sos' =>
        summary == null
            ? waiting
            : summary.activeSos == 0
            ? 'لا توجد بلاغات نشطة'
            : '${summary.activeSos} بلاغ نشط',
      'safety-count-route' =>
        summary == null
            ? waiting
            : summary.routeDeviationAlerts == 0
            ? 'لا توجد تنبيهات'
            : '${summary.routeDeviationAlerts} تنبيه',
      // Nothing detects suspicious payments yet, so no number is shown.
      'safety-count-fraud' => 'الكشف التلقائي غير متاح بعد',
      'safety-reference' => value((x) => 'بلاغ ${x.referenceNumber} • ${incidentStates[x.status]}'),
      'safety-category' => value((x) => incidentCategories[x.category] ?? x.category),
      'safety-trip' => value((x) => x.tripReference ?? 'دون رحلة'),
      'safety-updated' => value((x) => auditTime(x.updatedAt)),
      'safety-contact-title' => incident?.contactRole == 'captain' ? 'التواصل مع الكابتن' : 'التواصل مع الراكب',
      'safety-contact' => value((x) => x.contactPhone == null ? null : phoneText(x.contactPhone!)),
      'safety-assignee' => value((x) => x.assignedStaffName ?? 'لم يُعيَّن بعد'),
      'safety-decision-reference' => value((x) => x.referenceNumber),
      'safety-decision' => incidentDecisions.where((x) => x.$1 == desk.decision).firstOrNull?.$2 ?? 'اختر الإجراء',
      'safety-decider' => desk.decider?.$2 ?? 'أنا',
      'safety-trip-row' => _trip == null ? 'الاتصال بالدعم' : 'اتصال بالكابتن   •   مشاركة الرحلة',
      'safety-call-rider' => _trip == null ? 'لا توجد رحلة جارية' : 'اتصال بالراكب',
      _ => '—',
    };
  }

  @override
  Widget? value(String key, Text original) {
    if (key == 'safety-notes') {
      return shell.input(key, original, length: 2000, hint: 'أدخل التفاصيل', enabled: desk.incident != null);
    }
    return key.startsWith('safety-') ? slotText(original, text(key)) : null;
  }

  @override
  void enter(BuildContext context, int screen) {
    if (shell.role == 'control' && screen == 20) unawaited(desk.loadSummary());
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => [...shown, ..._rows(screen.number)];

  List<ScreenAction> _rows(int screen) {
    ScreenAction at(String id, String label, double y, [double h = 65]) =>
        ScreenAction('safety-$id', label, Rect.fromLTWH(20, y, 350, h), screen);
    return switch ((shell.role, screen)) {
      ('rider', 33) when _trip != null => [at('reach', 'اتصال بالكابتن أو مشاركة الرحلة', 615, 48)],
      ('rider', 34 || 36) when _trip != null => [at('reach', 'اتصال بالكابتن أو مشاركة الرحلة', 615, 48)],
      ('rider', 57) => [at('share-stop', 'إيقاف المشاركة', 196), at('share-trusted', 'إرسال إلى جهة الاتصال', 272)],
      ('captain', 3 || 4 || 6) when _trip != null => [at('call-rider', 'اتصال بالراكب', 671, 48)],
      ('captain', 18) => [
        at('accident', 'إبلاغ عن حادث', 115),
        at('share', 'مشاركة حالة الرحلة', 191),
        at('emergency', 'رقم الطوارئ', 267),
      ],
      ('control', 21) when desk.incident != null => [
        at('details', 'تفاصيل البلاغ', 115),
        at('contact', 'الاتصال بصاحب البلاغ', 343),
        if (_open && desk.may('assignIncident')) at('assign', 'تعيين مسؤول', 419),
      ],
      ('control', 63) when _open => [at('decision', 'القرار', 217, 75), at('decider', 'المسؤول', 308, 75)],
      _ => const [],
    };
  }

  bool get _open => desk.incident != null && desk.incident!.status != 'resolved';

  /// null: not a safety action. false: go to the original target.
  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (shell.role == 'rider') {
      if (action.id == 'safety-reach') {
        final way = await chooseFrom(c, 'رحلتك الآن', const [
          ('call', 'الاتصال بالكابتن'),
          ('share', 'مشاركة الرحلة'),
          ('support', 'الاتصال بالدعم'),
        ]);
        if (way == null || !shell.here(c)) return true;
        if (way == 'call') {
          await _call(c, 'captain');
          return true;
        }
        if (way == 'support') {
          await callSupport(c);
          return true;
        }
      }
      if (t == 57 && const [34, 36].contains(screen) || action.id == 'safety-reach') {
        if (_trip == null) {
          shell.notice(c, 'لا توجد رحلة جارية لمشاركتها');
          return true;
        }
        shell.go(c, 57);
        return true;
      }
      if (screen == 36 && t == 41) return false;
      if (screen == 41 && action.id == 'rider-41-fig-32:2602') {
        await _emergency(c);
        return true;
      }
      if (screen == 57) {
        if (action.id == 'rider-57-local-1-None-20-754') {
          await _share(c);
          return true;
        }
        if (action.id == 'safety-share-stop') {
          await _stop(c);
          return true;
        }
        if (action.id == 'safety-share-trusted') {
          if (trustedPhone() == null) {
            shell.go(c, 13);
          } else {
            await _share(c, trusted: true);
          }
          return true;
        }
      }
      return null;
    }
    if (shell.role == 'captain') {
      if (action.id == 'safety-call-rider') {
        await _call(c, 'rider');
        return true;
      }
      if (screen == 15 && t == 18) return false;
      if (screen != 18 || t == null) return null;
      switch (action.id) {
        case 'safety-accident':
          await _accident(c);
        case 'safety-share':
          await _share(c);
        case 'safety-emergency':
          await _emergency(c);
      }
      return true;
    }
    return _staff(c, screen, action);
  }

  Future<void> _share(BuildContext c, {bool trusted = false}) async {
    final trip = _trip;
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
      await _stop(c);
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
    await Clipboard.setData(ClipboardData(text: link.url));
    if (shell.here(c))
      shell.notice(
        c,
        target == null ? 'نُسخ الرابط. يعمل حتى نهاية الرحلة' : 'تعذر فتح التطبيق، فنسخنا الرابط لتلصقه بنفسك',
      );
  }

  Future<void> _stop(BuildContext c) async {
    final trip = _trip;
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

  Future<void> _emergency(BuildContext c) async {
    final phone = trustedPhone();
    final choice = await chooseFrom(c, 'الطوارئ', [
      ('sos', 'إرسال بلاغ طوارئ إلى فريق السلامة الآن'),
      ('support', 'الاتصال بفريق الدعم'),
      if (phone != null && dial != null) ('trusted', 'الاتصال بـ ${phoneText(phone)}'),
    ]);
    if (choice == null || !shell.here(c)) return;
    if (choice == 'support') {
      await callSupport(c);
      return;
    }
    if (choice == 'trusted') {
      if (!await dial!(phone!) && shell.here(c)) shell.notice(c, 'تعذر فتح الاتصال. اطلب الرقم ${phoneText(phone)}');
      return;
    }
    final sent = await desk.report('sos', 'طلب مساعدة عاجلة من التطبيق', _trip?.id);
    if (!shell.here(c)) return;
    shell.notice(
      c,
      sent == null
          ? '${desk.error ?? 'تعذر إرسال البلاغ'}. اتصل بالدعم الآن'
          : 'وصل بلاغك ${sent.referenceNumber} إلى فريق السلامة',
    );
    await callSupport(c);
  }

  Future<void> _accident(BuildContext c) async {
    final text = await askForText(c, 'إبلاغ عن حادث', 'ماذا حدث؟ وأين؟');
    if (text == null || !shell.here(c)) return;
    if (text.trim().isEmpty) {
      shell.notice(c, 'اكتب ما حدث أولًا');
      return;
    }
    final sent = await desk.report('accident', text.trim(), _trip?.id);
    if (shell.here(c))
      shell.notice(
        c,
        sent == null ? desk.error ?? 'تعذر إرسال البلاغ' : 'وصل بلاغك ${sent.referenceNumber} إلى فريق السلامة',
      );
  }

  Future<void> _call(BuildContext c, String party) async {
    final trip = _trip;
    if (trip == null) {
      shell.notice(c, 'الاتصال متاح أثناء الرحلة فقط');
      return;
    }
    if (desk.busy) return;
    final phone = await desk.contact(trip, party);
    if (!shell.here(c)) return;
    if (phone == null) {
      shell.notice(c, desk.error ?? 'تعذر الاتصال الآن');
      return;
    }
    if (dial != null && await dial!(phone)) return;
    if (shell.here(c)) shell.notice(c, 'تعذر فتح الاتصال. اطلب الرقم ${phoneText(phone)}');
  }

  Future<bool?> _staff(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (screen == 40 && action.id == 'control-40-fig-19:2222') {
      if (!desk.may('createTripContact')) {
        shell.notice(c, 'الاتصال بأطراف الرحلة خارج صلاحياتك');
        return true;
      }
      if (_trip == null) {
        shell.notice(c, 'الاتصال متاح أثناء الرحلة فقط');
        return true;
      }
      final party = await chooseFrom(c, 'الاتصال بالطرفين', [
        ('rider', 'الراكب ${_trip!.rider.displayName}'),
        ('captain', 'الكابتن ${_trip!.captain?.displayName ?? ''}'),
      ]);
      if (party != null && shell.here(c)) await _call(c, party);
      return true;
    }
    if (screen == 26 && t == 20) return false;
    if (screen == 20 && t != null) {
      if (desk.busy) return true;
      if (t == 42) {
        shell.notice(c, 'الكشف عن العمليات المشبوهة غير متاح بعد');
        return true;
      }
      if (!desk.may('listIncidents') || !desk.may('getIncident')) {
        shell.notice(c, 'البلاغات الأمنية خارج صلاحياتك');
        return true;
      }
      final (category, status) = switch (action.id) {
        'control-20-fig-19:2326' => ('sos', 'active'),
        'control-20-fig-19:2328' => ('routeDeviation', 'active'),
        'control-20-fig-32:2840' => (null, 'active'),
        _ => (null, null),
      };
      final rows = await desk.list(category: category, status: status);
      if (!shell.here(c)) return true;
      if (rows == null) {
        shell.notice(c, desk.error ?? 'تعذر تحميل البلاغات');
        return true;
      }
      if (rows.isEmpty) {
        shell.notice(c, status == null ? 'لا توجد بلاغات بعد' : 'لا توجد بلاغات نشطة');
        return true;
      }
      final id = rows.length == 1
          ? rows.single.id
          : await chooseFrom(c, 'البلاغات', [
              for (final x in rows)
                (
                  x.id,
                  '${x.referenceNumber} • ${incidentCategories[x.category] ?? x.category} • ${incidentStates[x.status]} • ${auditTime(x.createdAt)}',
                ),
            ]);
      if (id == null || !shell.here(c)) return true;
      await openIncident(c, id, t);
      return true;
    }
    if (screen == 21 && t != null) {
      final x = desk.incident;
      if (x == null) return true;
      if (t == 63) {
        if (x.status == 'resolved') {
          shell.notice(c, 'البلاغ مغلق');
          return true;
        }
        if (!desk.may('resolveIncident')) {
          shell.notice(c, 'تسجيل القرار خارج صلاحياتك');
          return true;
        }
        shell.field('safety-notes').clear();
        return false;
      }
      switch (action.id) {
        case 'safety-details':
          await _details(c, x);
        case 'safety-contact':
          await _contact(c, x);
        case 'safety-assign':
          final people = await desk.colleagues();
          if (!shell.here(c)) return true;
          final person = await chooseFrom(c, 'تعيين مسؤول', [for (final p in people) (p, p.$2)]);
          if (person == null || !shell.here(c)) return true;
          final done = await desk.assign(person.$1);
          if (shell.here(c)) shell.notice(c, done ? 'عُيّن المسؤول عن البلاغ' : desk.error ?? 'تعذر تعيين المسؤول');
      }
      return true;
    }
    if (screen == 63 && t != null) {
      if (desk.busy || desk.incident == null) return true;
      if (action.id == 'safety-decision') {
        final next = await chooseFrom(c, 'القرار', incidentDecisions);
        if (next != null) desk.choose(decision: next);
      } else if (action.id == 'safety-decider') {
        final people = await desk.colleagues();
        if (!shell.here(c)) return true;
        final person = await chooseFrom(c, 'المسؤول', [for (final p in people) (p, p.$2)]);
        if (person != null) desk.choose(staff: person);
      } else {
        await _decide(c);
      }
      return true;
    }
    return null;
  }

  Future<void> openIncident(BuildContext c, String id, int screen) async {
    final opened = await desk.open(id);
    if (!shell.here(c)) return;
    if (!opened) {
      shell.notice(c, desk.error ?? 'تعذر فتح البلاغ');
      return;
    }
    if (screen == 63 && !desk.may('resolveIncident')) {
      shell.notice(c, 'تسجيل القرار خارج صلاحياتك');
      return;
    }
    shell.field('safety-notes').clear();
    shell.go(c, screen);
  }

  Future<void> _decide(BuildContext c) async {
    final notes = shell.field('safety-notes').text.trim(), decision = desk.decision;
    if (decision == null) {
      shell.notice(c, 'اختر القرار أولًا');
      return;
    }
    if (decision.$1 != 'investigate' && notes.isEmpty) {
      shell.notice(c, 'اكتب سبب القرار');
      return;
    }
    if (decision.$1 == 'escalate' && (desk.decider == null || desk.decider!.$1 == desk.actorId)) {
      shell.notice(c, 'اختر الموظف الذي يُصعَّد إليه البلاغ');
      return;
    }
    final answer = await confirmChange(
      c,
      'مراجعة القرار',
      [
        'البلاغ ${desk.incident!.referenceNumber}',
        text('safety-decision'),
        'المسؤول: ${text('safety-decider')}',
        if (notes.isNotEmpty) 'السبب: $notes',
      ],
      const [('send', 'حفظ القرار')],
    );
    if (answer == null || !shell.here(c)) return;
    final done = await desk.decide(notes);
    if (!shell.here(c)) return;
    shell.notice(c, done ? 'حُفظ القرار في سجل التدقيق' : desk.error ?? 'تعذر حفظ القرار');
    if (done) Navigator.of(c).pop();
  }

  Future<void> _details(BuildContext c, Incident x) => _dialog(
    c,
    'بلاغ ${x.referenceNumber}',
    [
      '${incidentCategories[x.category] ?? x.category} • ${incidentStates[x.status]} • ${auditTime(x.createdAt)}',
      x.description ?? '',
      if (x.contactName != null) 'صاحب البلاغ: ${x.contactName}',
      if (x.location != null)
        'الموقع: ${x.location!.latitude.toStringAsFixed(5)}, ${x.location!.longitude.toStringAsFixed(5)}',
      if (x.decisionNotes != null) 'القرار: ${x.decisionNotes}',
    ],
    x.location == null
        ? null
        : Uri.parse('https://www.google.com/maps?q=${x.location!.latitude},${x.location!.longitude}'),
    'فتح الخريطة',
  );

  Future<void> _contact(BuildContext c, Incident x) async {
    final phone = x.contactPhone;
    if (phone == null) {
      shell.notice(c, 'رقم صاحب البلاغ غير متاح');
      return;
    }
    await _dialog(
      c,
      text('safety-contact-title'),
      [if (x.contactName != null) x.contactName!, phoneText(phone)],
      Uri(scheme: 'tel', path: phone),
      'اتصال',
    );
  }

  Future<void> _dialog(BuildContext c, String title, List<String> lines, Uri? link, String open) async {
    final go = await showDialog<bool>(
      context: c,
      builder: (d) => Directionality(
        textDirection: TextDirection.rtl,
        child: AlertDialog(
          title: Text(title),
          content: SingleChildScrollView(child: SelectableText(lines.join('\n'))),
          actions: [
            TextButton(onPressed: () => Navigator.pop(d, false), child: const Text('إغلاق')),
            if (link != null && openLink != null)
              FilledButton(onPressed: () => Navigator.pop(d, true), child: Text(open)),
          ],
        ),
      ),
    );
    if (go == true && !await openLink!(link!) && shell.here(c)) shell.notice(c, 'تعذر فتح الرابط');
  }
}
