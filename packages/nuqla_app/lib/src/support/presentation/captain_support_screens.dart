import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/choice_sheet.dart';
import '../support_desk.dart';
import 'support_screens.dart';

/// Help and one ticket on the original captain 17, 27, 35 and 46.
final class CaptainSupportScreens extends SupportScreens {
  CaptainSupportScreens(super.shell, super.desk, super.picker, {super.dial, required this.viewedTrip});

  /// The trip of the history that is in front.
  final Trip? Function() viewedTrip;

  @override
  int get rowCount => 3;

  @override
  (String, String) rowText(Ticket ticket) => (
    '${ticket.referenceNumber} • ${supportStatus(ticket)}',
    '${ticket.subject} • ${ticket.requesterDisplayName ?? 'العميل'}',
  );

  @override
  final rows = {
    27: [
      SupportScreens.rowAt(27, 'category', 'نوع المشكلة', 125, 75),
      SupportScreens.rowAt(27, 'message', 'الوصف', 216, 75),
      SupportScreens.rowAt(27, 'image', 'مرفقات', 307, 75),
    ],
    35: [
      SupportScreens.rowAt(35, 'conversation', 'المحادثة', 272),
      SupportScreens.rowAt(35, 'conversation-files', 'المرفقات', 348),
    ],
    46: [SupportScreens.rowAt(46, 'message', 'الرسالة', 217, 75), SupportScreens.rowAt(46, 'image', 'المرفق', 308, 75)],
  };

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 35 ? desk.again() : null;

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (t == null) return null;
    if (t == 17) return false;
    if (screen == 30 && t == 27) {
      begin('trip', viewedTrip());
      return false;
    }
    if (!const [17, 27, 35, 46].contains(screen)) return null;
    if (await shell.occupied(c, desk, () => desk.busy) || await draft(c, action.id)) return true;
    switch (screen) {
      case 17 when t == 27:
        begin(null);
        return false;
      case 17 when action.id == 'captain-17-fig-19:2188':
        await contact(c);
      case 17:
        await _openOne(c);
      case 35 when desk.ticket == null:
        return true;
      case 35 when desk.ticket!.status == 'closed':
        shell.notice(c, 'التذكرة مغلقة. افتح تذكرة جديدة إذا احتجت المساعدة.');
      case 35:
        begin(null);
        return false;
      case 46:
        await _reply(c);
      default:
        await submit(c, t, open: true);
    }
    return true;
  }

  Future<void> _openOne(BuildContext c) async {
    await desk.load();
    if (!shell.here(c)) return;
    final tickets = desk.reader.items;
    if (tickets.isEmpty) return failed(c, 'لا توجد تذاكر بعد');
    final id = tickets.length == 1
        ? tickets.single.id
        : await chooseFrom(c, 'تذاكري', [for (final t in tickets) (t.id, '${t.subject} • ${supportStatus(t)}')]);
    if (id != null && shell.here(c)) await openId(c, id);
  }

  Future<void> openId(BuildContext c, String id) async {
    if (!await desk.open(id)) return failed(c, 'تعذر فتح التذكرة');
    if (shell.here(c)) shell.go(c, 35);
  }

  Future<void> _reply(BuildContext c) async {
    final message = shell.text('support-message');
    if (message.isEmpty) return shell.notice(c, 'اكتب ردك أولًا');
    final sent = await desk.reply(desk.ticket!.id, message);
    if (!shell.here(c)) return;
    if (!sent) return failed(c, 'تعذر إرسال الرد');
    shell.field('support-message').clear();
    Navigator.of(c).pop();
  }
}
