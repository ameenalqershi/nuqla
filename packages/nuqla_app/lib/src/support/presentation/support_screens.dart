import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/row_icons.dart';
import '../../documents/document_picker.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../../trips/trip_text.dart';
import '../../shared/list_filter.dart';
import '../support_desk.dart';
import '../ticket_conversation.dart';
import 'message_editor.dart';

/// What the support screens of the three apps share: one open ticket, one
/// draft with its choices, and the conversation.
abstract class SupportScreens extends ScreenFeature {
  SupportScreens(this.shell, this.desk, this.picker, {this.dial});

  final ScreenShell shell;
  final SupportDesk desk;
  final DocumentPicker picker;
  final Future<bool> Function(String)? dial;

  /// The tickets that fit on the list of this app.
  int get rowCount;

  /// Title and second line of one ticket in that list.
  (String, String) rowText(Ticket ticket);

  String reply(Ticket ticket) =>
      ticket.messages.where((m) => m.senderId != desk.actorId).lastOrNull?.body.replaceAll('\n', ' ') ??
      'بانتظار رد الدعم';

  /// The rows this app adds to its screens, with their place on the design.
  Map<int, List<ScreenAction>> get rows;

  static ScreenAction rowAt(int screen, String id, String label, double top, [double height = 65]) =>
      ScreenAction('support-$id', label, Rect.fromLTWH(20, top, 350, height), screen);

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => [...shown, ...?rows[screen.number]];

  @override
  Widget? value(String key, Text original) => key.startsWith('support-') ? slotText(original, _text(key)) : null;

  String _text(String key) {
    final x = desk, t = x.ticket, typed = shell.text('support-message');
    if (key.startsWith('support-row-')) return _rowText(key);
    return switch (key) {
      'support-subject' => supportCategories[x.category] ?? 'اختر الموضوع',
      'support-trip' => x.tripLabel ?? 'اختياري',
      'support-message' => typed.isEmpty ? 'اضغط للكتابة' : typed.replaceAll('\n', ' '),
      'support-attachment' => x.image == null ? 'إرفاق صورة (اختياري)' : 'صورة جاهزة للإرسال',
      'support-closed-title' => x.closedList ? 'العودة إلى التذاكر الجارية' : 'التذاكر المغلقة',
      'support-closed-note' =>
        x.requester != null
            ? 'تذاكر ${riderName(x.requester!)} فقط'
            : x.closedThisWeek == null
            ? ''
            : 'أغلقت ${x.closedThisWeek} هذا الأسبوع',
      'support-ticket-title' => t == null ? 'التذكرة' : 'تذكرة ${t.referenceNumber}',
      'support-ticket-reference' => t?.referenceNumber ?? '—',
      'support-ticket-status' => t == null ? (x.busy ? 'جارٍ التحميل' : '—') : supportStatus(t),
      'support-ticket-subject' => t?.subject ?? '—',
      'support-ticket-requester' => t?.requesterDisplayName ?? '—',
      'support-ticket-trip' => t == null ? '—' : (t.tripReference == null ? 'غير مرتبطة برحلة' : tripReference(t.tripReference!)),
      'support-ticket-staff' => t == null ? '—' : t.assignedStaffName ?? 'لم تُسند بعد',
      'support-ticket-reply' => t == null ? '—' : reply(t),
      'support-ticket-files' => switch (t?.messages.expand((m) => m.attachments ?? const <Attachment>[]).length ?? 0) {
        0 => 'لا توجد مرفقات',
        1 => 'صورة واحدة',
        final n => '$n صور',
      },
      'support-edit-status' => switch (x.editStatus) {
        'open' => 'إعادة إلى الانتظار',
        'inProgress' => 'قيد المعالجة',
        'closed' => 'إغلاق التذكرة',
        _ => '—',
      },
      'support-edit-staff' => switch (x.editStatus) {
        'open' => 'بلا مسؤول',
        'closed' => x.ticket?.assignedStaffName ?? 'بلا مسؤول',
        _ => x.staffName ?? '—',
      },
      _ => '—',
    };
  }

  @override
  IconData? rowIcon(String key) {
    if (!key.startsWith('support-icon-')) return null;
    final index = rowOf(key), rows = desk.window(rowCount);
    return index < rows.length ? subjectIcons[rows[index].category] ?? subjectIcons['other'] : null;
  }

  String _rowText(String key) {
    final index = int.parse(key.split('-').last), title = key.contains('title'), x = desk, rows = x.window(rowCount);
    if (index < rows.length) {
      final (first, second) = rowText(rows[index]);
      return title ? first : second;
    }
    if (index != 0 || !title) return '';
    return x.busy
        ? 'جارٍ التحميل'
        : !x.may('listTickets')
        ? 'التذاكر غير متاحة'
        : x.error != null
        ? 'تعذر تحميل التذاكر'
        : 'لا توجد تذاكر';
  }

  void begin(String? category, [Trip? trip]) {
    desk.begin(category, trip: trip);
    shell.field('support-message').clear();
  }

  void failed(BuildContext c, String text) {
    if (shell.here(c)) shell.notice(c, desk.error ?? text);
  }

  Future<void> contact(BuildContext c) async {
    final contact = await desk.contact();
    if (!shell.here(c)) return;
    final phone = contact?.phone, text = phone ?? contact?.uri;
    if (text == null) {
      shell.notice(c, 'رقم الدعم غير متاح الآن. افتح تذكرة وسنرد عليك.');
      return;
    }
    final dial = this.dial,
        call = await showDialog<bool>(
          context: c,
          builder: (d) => AlertDialog(
            title: const Text('الاتصال بالدعم'),
            content: SelectableText(text, textDirection: TextDirection.ltr),
            actions: [
              TextButton(onPressed: () => Navigator.pop(d, false), child: const Text('إغلاق')),
              if (phone != null && this.dial != null)
                FilledButton(
                  key: const ValueKey('support-call'),
                  onPressed: () => Navigator.pop(d, true),
                  child: const Text('اتصال'),
                ),
            ],
          ),
        );
    if (call == true && !await dial!(phone!) && shell.here(c)) shell.notice(c, 'تعذر فتح الاتصال. اطلب الرقم $phone');
  }

  Future<void> _write(BuildContext c) async {
    final value = await showDialog<String>(
      context: c,
      builder: (_) => MessageEditor(shell.field('support-message').text),
    );
    if (value == null || shell.disposed) return;
    shell.field('support-message').text = value;
    shell.redraw();
  }

  Future<void> conversation(BuildContext c, {bool reply = false}) => showModalBottomSheet<void>(
    context: c,
    isScrollControlled: true,
    builder: (_) => TicketConversation(desk, canReply: reply),
  );

  Future<void> _chooseTrip(BuildContext c) async {
    final trips = await desk.recentTrips();
    if (!shell.here(c)) return;
    if (trips.isEmpty) return failed(c, 'لا توجد رحلات');
    final trip = await chooseFrom(c, 'اختر الرحلة', [
      for (final t in trips) (t, '${t.destination.label} • ${tripStatusText(t)}'),
    ]);
    if (trip != null) desk.chooseTrip(trip);
  }

  /// Presses on the rows of [rows]; false for the original actions.
  Future<bool> draft(BuildContext c, String id) async {
    switch (id) {
      case 'support-category':
        final value = await chooseFrom(c, 'نوع المشكلة', [for (final e in supportCategories.entries) (e.key, e.value)]);
        if (value != null) desk.chooseCategory(value);
      case 'support-trip':
        await _chooseTrip(c);
      case 'support-message':
        await _write(c);
      case 'support-image':
        if (await picker.image(c) case final image?) desk.setImage(image);
      case 'support-conversation' || 'support-conversation-files':
        if (desk.ticket != null) await conversation(c);
      default:
        return false;
    }
    return true;
  }

  /// Sends a new ticket and opens [next] when the server has it.
  Future<void> submit(BuildContext c, int next, {bool open = false}) async {
    final message = shell.text('support-message');
    if (desk.category == null) {
      return shell.notice(c, message.isEmpty ? 'اختر الموضوع واكتب التفاصيل' : 'اختر الموضوع أولًا');
    }
    if (message.isEmpty) return shell.notice(c, 'اكتب تفاصيل المشكلة');
    final created = await desk.submit(message);
    if (!shell.here(c)) return;
    if (created == null) return failed(c, 'تعذر إرسال الطلب');
    shell.field('support-message').clear();
    shell.notice(c, 'وصل طلبك إلى الدعم برقم ${created.referenceNumber}');
    if (open) await desk.open(created.id);
    if (shell.here(c)) shell.go(c, next, replace: true);
  }
}
