import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/list_handoff.dart';
import '../support_desk.dart';
import 'support_screens.dart';

/// All tickets and their handling on the original control 19, 41 and 64.
final class ControlSupportScreens extends SupportScreens {
  ControlSupportScreens(super.shell, super.desk, super.picker, {super.dial, required this.handoff});

  final ListHandoff handoff;

  @override
  int get rowCount => 3;

  @override
  (String, String) rowText(Ticket ticket) => (
    '${ticket.referenceNumber} • ${supportStatus(ticket)}',
    '${ticket.subject} • ${ticket.requesterDisplayName ?? 'العميل'}',
  );

  /// Staff answer the newest message, whoever wrote it.
  @override
  String reply(Ticket ticket) => ticket.messages.last.body.replaceAll('\n', ' ');

  @override
  final rows = {
    41: [SupportScreens.rowAt(41, 'conversation', 'المحادثة', 500)],
    64: [
      SupportScreens.rowAt(64, 'status', 'الحالة', 217, 75),
      SupportScreens.rowAt(64, 'staff', 'المسؤول', 308, 75),
      SupportScreens.rowAt(64, 'message', 'الرد', 399, 75),
    ],
  };

  static const _tickets = {'control-19-fig-19:2318': 0, 'control-19-fig-19:2320': 1, 'control-19-fig-19:2322': 2};

  @override
  Future<void>? refresh(BuildContext context, int screen) => switch (screen) {
    19 when desk.atTop => desk.fresh(),
    41 => desk.again(),
    _ => null,
  };

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 19) unawaited(_load(context));
  }

  /// The ticket on the screens above may just have been closed.
  @override
  void resume(BuildContext context, int screen) {
    if (screen == 19) unawaited(desk.countClosed());
  }

  Future<void> _load(BuildContext c) async {
    await desk.load(of: handoff.takeTickets()?.rider);
    if (desk.error != null && shell.here(c)) shell.notice(c, desk.error!);
  }

  @override
  bool hasBelow(int screen) => screen == 19 && desk.hasBelow(rowCount);

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    if (screen != 19) return false;
    if (velocity.abs() >= 100) await desk.move(rowCount, velocity < 0);
    return true;
  }

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (t == null) return null;
    if (screen == 26 && t == 19) return false;
    if (!const [19, 41, 64].contains(screen)) return null;
    if (await shell.occupied(c, desk, () => desk.busy) || await draft(c, action.id)) return true;
    switch (screen) {
      case 19:
        await _list(c, action.id);
      case 41 when desk.ticket != null:
        return _mayAnswer(c);
      case 64 when action.id == 'support-status':
        await _chooseStatus(c);
      case 64 when action.id == 'support-staff':
        await _chooseStaff(c);
      case 64:
        await _save(c);
    }
    return true;
  }

  Future<void> _list(BuildContext c, String id) async {
    if (!desk.may('listTickets')) {
      shell.denied(c, 'تذاكر الدعم خارج صلاحياتك');
      return;
    }
    if (id == 'control-19-fig-19:2324') {
      await desk.load(closed: !desk.closedList, of: desk.requester);
      if (desk.error != null) failed(c, '');
      return;
    }
    final shown = desk.window(rowCount), index = _tickets[id] ?? rowCount;
    if (index >= shown.length) {
      shell.notice(c, shown.isEmpty ? 'لا توجد تذاكر في هذه القائمة' : 'لا توجد تذكرة أخرى في هذه القائمة');
      return;
    }
    if (!await desk.open(shown[index].id)) return failed(c, 'تعذر فتح التذكرة');
    if (shell.here(c)) shell.go(c, 41);
  }

  /// False opens the original reply screen.
  bool _mayAnswer(BuildContext c) {
    if (desk.ticket!.status == 'closed') {
      shell.notice(c, 'التذكرة مغلقة');
      return true;
    }
    if (!desk.may('updateTicket') || !desk.may('addTicketMessage')) {
      shell.denied(c, 'الرد على التذاكر خارج صلاحياتك');
      return true;
    }
    shell.field('support-message').clear();
    return false;
  }

  Future<void> _chooseStatus(BuildContext c) async {
    final value = await chooseFrom(c, 'الحالة', [
      ('inProgress', 'قيد المعالجة'),
      if (desk.may('closeTicket')) ('closed', 'إغلاق التذكرة'),
      ('open', 'إعادة إلى الانتظار'),
    ]);
    if (value != null) desk.chooseStatus(value);
  }

  Future<void> _chooseStaff(BuildContext c) async {
    if (desk.editStatus == 'closed') return shell.notice(c, 'التذكرة المغلقة تبقى لمسؤولها الحالي');
    final people = await desk.colleagues();
    if (!shell.here(c)) return;
    final person = await chooseFrom(c, 'المسؤول', [for (final p in people) (p, p.$2)]);
    if (person != null) desk.chooseStaff(person.$1, person.$2);
  }

  Future<void> _save(BuildContext c) async {
    final message = shell.text('support-message');
    if (desk.editStatus == 'closed' && message.isEmpty) return shell.notice(c, 'اكتب للعميل سبب الإغلاق أو الحل');
    if (desk.unchanged(message)) return shell.notice(c, 'لا جديد لحفظه. غيّر الحالة أو المسؤول، أو اكتب ردًا');
    final done = await desk.save(message);
    if (!shell.here(c)) return;
    if (!done) return failed(c, 'تعذر حفظ التذكرة');
    shell.field('support-message').clear();
    final navigator = Navigator.of(c)..pop();
    shell.notice(navigator.context, message.isEmpty ? 'حُفظت التذكرة' : 'أُرسل ردك إلى العميل');
  }
}
