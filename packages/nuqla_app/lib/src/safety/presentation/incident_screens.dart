import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/phone_number.dart';
import '../../shared/yemen_time.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../safety_desk.dart';
import 'trip_contact.dart';
import '../../trips/trip_text.dart';

/// Safety reports as staff follow them, on the original control 20, 21 and 63,
/// and the calls to both sides of a trip on 40.
final class IncidentScreens extends ScreenFeature {
  IncidentScreens(this.shell, this.desk, this.contact, {this.openLink});

  final ScreenShell shell;
  final SafetyDesk desk;
  final TripContact contact;
  final Future<bool> Function(Uri)? openLink;

  bool get _open => desk.incident != null && desk.incident!.status != 'resolved';

  @override
  Future<void>? refresh(BuildContext context, int screen) => switch (screen) {
    20 => desk.loadSummary(),
    21 when desk.incident != null => desk.open(desk.incident!.id),
    _ => null,
  };

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 20) unawaited(desk.loadSummary());
  }

  @override
  Widget? value(String key, Text original) {
    if (key == 'safety-notes') {
      return shell.input(key, original, length: 2000, hint: 'أدخل التفاصيل', enabled: desk.incident != null);
    }
    return key.startsWith('safety-') ? slotText(original, _text(key)) : null;
  }

  static String _active(int n) => switch (n) {
    1 => 'بلاغ نشط واحد',
    2 => 'بلاغان نشطان',
    _ when n % 100 >= 3 && n % 100 <= 10 => '$n بلاغات نشطة',
    _ => '$n بلاغًا نشطًا',
  };

  String _text(String key) {
    final incident = desk.incident, summary = desk.summary, waiting = desk.busy ? 'جارٍ التحميل' : 'غير متاح';
    String value(String? Function(Incident) read) => incident == null ? waiting : read(incident) ?? '—';
    return switch (key) {
      'safety-count-sos' =>
        summary == null
            ? waiting
            : summary.activeSos == 0
            ? 'لا توجد بلاغات نشطة'
            : _active(summary.activeSos),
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
      'safety-trip' => value((x) => x.tripReference == null ? 'دون رحلة' : tripReference(x.tripReference!)),
      'safety-updated' => value((x) => auditTime(x.updatedAt)),
      'safety-contact-title' => incident?.contactRole == 'captain' ? 'التواصل مع الكابتن' : 'التواصل مع الراكب',
      'safety-contact' => value((x) => x.contactPhone == null ? null : phoneText(x.contactPhone!)),
      'safety-assignee' => value((x) => x.assignedStaffName ?? 'لم يُعيَّن بعد'),
      'safety-decision-reference' => value((x) => x.referenceNumber),
      'safety-decision' => incidentDecisions.where((x) => x.$1 == desk.decision).firstOrNull?.$2 ?? 'اختر الإجراء',
      'safety-decider' => desk.decider?.$2 ?? 'أنا',
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    ScreenAction at(String id, String label, double y, [double h = 65]) =>
        ScreenAction('safety-$id', label, Rect.fromLTWH(20, y, 350, h), screen.number);
    return [
      ...shown,
      ...switch (screen.number) {
        21 when desk.incident != null => [
          at('details', 'تفاصيل البلاغ', 115),
          at('contact', 'الاتصال بصاحب البلاغ', 343),
          if (_open && desk.may('assignIncident')) at('assign', 'تعيين مسؤول', 419),
        ],
        63 when _open => [at('decision', 'القرار', 217, 75), at('decider', 'المسؤول', 308, 75)],
        _ => const [],
      },
    ];
  }

  /// null: not a safety action. false: go to the original target.
  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    return switch (screen) {
      40 when action.id == 'control-40-fig-19:2222' => await _callParty(c),
      26 when t == 20 => false,
      20 when t != null => await _chooseIncident(c, action.id, t),
      21 when t != null => await _follow(c, action.id, t),
      63 when t != null => await _prepareDecision(c, action.id),
      _ => null,
    };
  }

  /// Staff reach either side of a running trip from its details.
  Future<bool> _callParty(BuildContext c) async {
    if (!desk.may('createTripContact')) {
      shell.denied(c, 'الاتصال بأطراف الرحلة خارج صلاحياتك');
      return true;
    }
    if (contact.running == null) {
      shell.notice(c, 'الاتصال متاح أثناء الرحلة فقط');
      return true;
    }
    final party = await chooseFrom(c, 'الاتصال بالطرفين', [
      ('rider', 'الراكب ${contact.running!.rider.displayName}'),
      ('captain', 'الكابتن ${contact.running!.captain?.displayName ?? ''}'),
    ]);
    if (party != null && shell.here(c)) await contact.call(c, party);
    return true;
  }

  /// The counters of the safety centre open the reports they count.
  Future<bool> _chooseIncident(BuildContext c, String button, int to) async {
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    if (to == 42) {
      shell.notice(c, 'الكشف عن العمليات المشبوهة غير متاح بعد');
      return true;
    }
    if (!desk.may('listIncidents') || !desk.may('getIncident')) {
      shell.denied(c, 'البلاغات الأمنية خارج صلاحياتك');
      return true;
    }
    final (category, status) = switch (button) {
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
    await _openIncident(c, id, to);
    return true;
  }

  Future<bool> _follow(BuildContext c, String button, int to) async {
    final x = desk.incident;
    if (x == null) return true;
    if (to == 63) {
      if (x.status == 'resolved') {
        shell.notice(c, 'البلاغ مغلق');
        return true;
      }
      if (!desk.may('resolveIncident')) {
        shell.denied(c, 'تسجيل القرار خارج صلاحياتك');
        return true;
      }
      shell.field('safety-notes').clear();
      return false;
    }
    switch (button) {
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

  Future<bool> _prepareDecision(BuildContext c, String button) async {
    if (desk.busy || desk.incident == null) return true;
    if (button == 'safety-decision') {
      final next = await chooseFrom(c, 'القرار', incidentDecisions);
      if (next != null) desk.choose(decision: next);
    } else if (button == 'safety-decider') {
      final people = await desk.colleagues();
      if (!shell.here(c)) return true;
      final person = await chooseFrom(c, 'المسؤول', [for (final p in people) (p, p.$2)]);
      if (person != null) desk.choose(staff: person);
    } else {
      await _decide(c);
    }
    return true;
  }

  Future<void> _openIncident(BuildContext c, String id, int screen) async {
    final opened = await desk.open(id);
    if (!shell.here(c)) return;
    if (!opened) {
      shell.notice(c, desk.error ?? 'تعذر فتح البلاغ');
      return;
    }
    if (screen == 63 && !desk.may('resolveIncident')) {
      shell.denied(c, 'تسجيل القرار خارج صلاحياتك');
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
        _text('safety-decision'),
        'المسؤول: ${_text('safety-decider')}',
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
      _text('safety-contact-title'),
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
