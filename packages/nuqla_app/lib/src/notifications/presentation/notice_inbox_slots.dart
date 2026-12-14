import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../application/notice_inbox_controller.dart';

/// Nonvisual adapter for the three original rows of R58 and C19.
/// These action IDs describe design positions, NOT the type of a live notice.
/// The runtime must intercept them and use the selected Notice.id; never fall
/// through to the original sample trip/payment/promotion/document destinations.
final class NoticeInboxSlots {
  NoticeInboxSlots(this.controller, {required this.role}) {
    if (role != 'rider' && role != 'captain') {
      throw ArgumentError('Only the original rider/captain inboxes are supported');
    }
  }
  final NoticeInboxController controller;
  final String role;

  static const int pageSize = 3;
  static const _actions = {
    'rider': ['rider-58-fig-32:2614', 'rider-58-fig-32:2616',
      'rider-58-fig-32:2618'],
    'captain': ['captain-19-local-1-51-20-115',
      'captain-19-local-2-16-20-191', 'captain-19-local-3-13-20-267'],
  };

  bool handlesAction(String actionId) => _actions[role]!.contains(actionId);
  Notice? noticeForAction(String actionId, {int offset = 0}) {
    final index = _actions[role]!.indexOf(actionId);
    if (index < 0 || controller.busy || !controller.canRead) return null;
    return _notice(index, offset);
  }

  /// Keep the original card geometry and back action, but expose only
  /// authorized, populated cards as interactive accessibility targets.
  /// Even if a host accidentally follows a projected target, no sample
  /// trip/payment/promotion/document destination remains on the card.
  List<ScreenAction> actionsFor(ScreenSpec screen, {int offset = 0}) {
    if (screen.number != (role == 'rider' ? 58 : 19)) {
      return screen.actions;
    }
    final actions = <ScreenAction>[];
    for (final original in screen.actions) {
      if (!handlesAction(original.id)) {
        actions.add(original);
        continue;
      }
      final notice = noticeForAction(original.id, offset: offset);
      if (notice == null) continue;
      actions.add(ScreenAction(original.id, notice.title, original.rect, null,
        visible: original.visible));
    }
    return List.unmodifiable(actions);
  }

  Notice? _notice(int index, int offset) {
    if (offset < 0 || offset % pageSize != 0 ||
        !controller.canList || !controller.loaded || controller.error != null) {
      return null;
    }
    final items = controller.items;
    final row = offset + index;
    return row < items.length ? items[row] : null;
  }

  /// Return null only for an unrelated binding, never the Figma fixture text
  /// for a recognized inbox slot. Empty/loading/denied/error are distinct.
  String? textFor(String binding, {int offset = 0}) {
    final match = RegExp('^inbox-$role-([1-3])-(title|body|time|unread)\$')
        .firstMatch(binding);
    if (match == null) return null;
    final index = int.parse(match.group(1)!) - 1;
    final field = match.group(2)!;
    final notice = _notice(index, offset);
    if (notice != null) {
      return switch (field) {
        'title' => notice.title,
        'body' => notice.body,
        'time' => _utcTime(notice.createdAt),
        'unread' => notice.readAt == null ? '•' : '',
        _ => '',
      };
    }
    if (field != 'title' || index != 0 || offset != 0) return '';
    if (!controller.canList) return 'الإشعارات غير متاحة';
    if (controller.error != null) return 'تعذر تحميل الإشعارات';
    if (controller.busy) return 'جارٍ التحميل';
    if (controller.empty) return 'لا توجد إشعارات';
    return '';
  }

  String _utcTime(DateTime time) {
    final value = time.toUtc();
    String two(int n) => n.toString().padLeft(2, '0');
    return '${value.year}-${two(value.month)}-${two(value.day)} '
        '${two(value.hour)}:${two(value.minute)} UTC';
  }
}
