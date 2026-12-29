import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../support_desk.dart';
import 'support_screens.dart';

/// Help and tickets on the original rider 41, 54 and 59.
final class RiderSupportScreens extends SupportScreens {
  RiderSupportScreens(super.shell, super.desk, super.picker, {super.dial, required this.runningTrip});

  final Trip? Function() runningTrip;

  @override
  int get rowCount => 2;

  @override
  (String, String) rowText(Ticket ticket) => (ticket.subject, '${ticket.referenceNumber} • ${supportStatus(ticket)}');

  @override
  final rows = {
    54: [
      SupportScreens.rowAt(54, 'category', 'الموضوع', 126, 75),
      SupportScreens.rowAt(54, 'trip', 'رقم الرحلة', 217, 75),
      SupportScreens.rowAt(54, 'message', 'الوصف', 308, 75),
      SupportScreens.rowAt(54, 'image', 'مرفقات', 399, 75),
    ],
    59: [
      SupportScreens.rowAt(59, 'row-0', 'التذكرة الأولى', 120),
      SupportScreens.rowAt(59, 'row-1', 'التذكرة الثانية', 196),
    ],
  };

  /// Only a row with a ticket is a button, and it is announced as that ticket.
  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    final all = super.actions(screen, shown);
    if (screen.number != 59) return all;
    final tickets = desk.window(rowCount);
    return [
      for (final a in all)
        if (!a.id.startsWith('support-row-'))
          a
        else if (int.parse(a.id.split('-').last) case final row when row < tickets.length)
          ScreenAction(a.id, tickets[row].subject, a.rect, a.target, visible: a.visible),
    ];
  }

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 59 && desk.atTop ? desk.fresh() : null;

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 59) unawaited(_load(context));
  }

  Future<void> _load(BuildContext c) async {
    await desk.load();
    if (desk.error != null && shell.here(c)) shell.notice(c, desk.error!);
  }

  @override
  bool hasBelow(int screen) => screen == 59 && desk.hasBelow(rowCount);

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    if (screen != 59) return false;
    if (velocity.abs() >= 100) await desk.move(rowCount, velocity < 0);
    return true;
  }

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (t == null) return null;
    if (t == 41) return false;
    if (!const [41, 54, 59].contains(screen)) return null;
    if (await shell.occupied(c, desk, () => desk.busy) || await draft(c, action.id)) return true;
    if (action.id.startsWith('support-row-')) {
      await _open(c, int.parse(action.id.split('-').last));
      return true;
    }
    switch (screen) {
      case 41:
        return _topic(c, action);
      case 59:
        begin(null);
        return false;
      default:
        await submit(c, t);
        return true;
    }
  }

  Future<bool> _topic(BuildContext c, ScreenAction action) async {
    if (action.target == 59) return false;
    if (action.id != 'rider-41-fig-32:2602') {
      begin(switch (action.id) {
        'rider-41-fig-32:2600' => 'trip',
        'rider-41-fig-32:2604' => 'payment',
        _ => null,
      });
      return false;
    }
    await contact(c);
    if (!shell.here(c)) return true;
    begin('safety', runningTrip());
    shell.go(c, 54);
    return true;
  }

  Future<void> _open(BuildContext c, int index) async {
    final shown = desk.window(rowCount);
    if (index < shown.length) await openId(c, shown[index].id);
  }

  Future<void> openId(BuildContext c, String id) async {
    if (!await desk.open(id)) return failed(c, 'تعذر فتح التذكرة');
    if (!shell.here(c)) return;
    desk.begin(null);
    await conversation(c, reply: true);
  }
}
