import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/yemen_time.dart';
import '../../shell/row_icons.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/session_gate.dart';
import '../../shell/slot_text.dart';
import '../application/notice_inbox_controller.dart';
import 'notice_inbox_slots.dart';

/// What a notice is about: the name of the answer that opens it, and how it opens.
typedef NoticeSubject = ({String label, Future<void> Function(BuildContext, Notice) open});

/// Notices on the original rider 58 and captain 19.
final class InboxScreens extends ScreenFeature {
  InboxScreens(this.shell, this.inbox, this.gate, {this.subjects = const {}}) : _slots = NoticeInboxSlots(inbox, role: shell.role) {
    inbox.suspendSession();
    gate.follow((session) {
      _offset = 0;
      // Cancel the old subscription before the completed session is admitted.
      inbox.suspendSession();
      if (session != null) inbox.resumeSession(session);
    });
  }

  final ScreenShell shell;
  final NoticeInboxController inbox;
  final SessionGate gate;
  final NoticeInboxSlots _slots;

  /// By the kind of the thing a notice names, or by the kind of the notice when it names none.
  final Map<String, NoticeSubject> subjects;
  int _offset = 0;

  static const _entries = {
    'rider-02-fig-32:2538',
    'captain-15-fig-32:2712',
    'captain-53-fig-32:2688',
    'captain-01-fig-32:2672',
  };

  int get _screen => shell.role == 'rider' ? 58 : 19;

  /// Unlike [ScreenShell.here], a session that ended is checked by the gate.
  bool _front(BuildContext c) => c.mounted && ModalRoute.of(c)?.isCurrent == true;

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('inbox-')) return null;
    if (!gate.open) return slotText(original, key.endsWith('-1-title') ? 'الإشعارات غير متاحة' : '');
    return slotText(original, _slots.textFor(key, offset: _offset) ?? '');
  }

  @override
  IconData? rowIcon(String key) => !key.startsWith('inbox-captain-icon-') || !gate.open
      ? null
      : subjectIcons[_slots.noticeAt(rowOf(key), _offset)?.kind.split('.').first];

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    if (screen.number != _screen) return shown;
    return gate.open
        ? _slots.actionsFor(screen, offset: _offset)
        : [
            for (final a in shown)
              if (!_slots.handlesAction(a.id)) a,
          ];
  }

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == _screen && gate.open && _offset == 0 && !inbox.wentOn ? inbox.load() : null;

  @override
  void enter(BuildContext context, int screen) {
    _offset = 0;
    inbox.reset();
    if (screen == _screen && gate.open) unawaited(inbox.load());
  }

  @override
  void resume(BuildContext context, int screen) {
    if (screen == _screen) enter(context, screen);
  }

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (screen != _screen) return _entries.contains(action.id) ? false : null;
    if (_slots.handlesAction(action.id)) {
      await _read(c, action);
      return true;
    }
    if (action.target != null) return true;
    _offset = 0;
    inbox.reset();
    return false;
  }

  Future<void> _read(BuildContext c, ScreenAction action) async {
    final item = _slots.noticeForAction(action.id, offset: _offset), session = gate.session;
    if (!gate.open || item == null || action.label != item.title || !_front(c)) return;
    final reading = item.readAt == null ? inbox.markRead(item.id) : Future.value(true),
        // An offer is over in seconds: the trip it named belongs to someone else by now.
        subject = item.kind == 'trip.offer' ? null : subjects[item.resourceKind ?? item.kind];
    // A row holds one line of the text; the whole of it is read here.
    final answer = await confirmChange(
      c,
      item.title,
      [item.body, auditTime(item.createdAt)],
      [if (subject != null) ('open', subject.label)],
      cancel: 'إغلاق',
    );
    final done = await reading;
    if (!gate.open || !identical(session, gate.session) || !c.mounted || !_front(c)) return;
    if (_offset >= inbox.items.length) _offset = 0;
    shell.redraw();
    if (!done && inbox.error != null) shell.notice(c, inbox.error!);
    if (answer != null) await subject!.open(c, item);
  }

  @override
  bool hasBelow(int screen) => 
      screen == _screen &&
      gate.open &&
      (_offset + NoticeInboxSlots.pageSize < inbox.items.length || inbox.hasMore);

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    if (screen != _screen) return false;
    if (!gate.open || velocity.abs() < 100 || inbox.busy || !_front(c)) return true;
    const page = NoticeInboxSlots.pageSize;
    final session = gate.session;
    if (velocity < 0) {
      if (_offset + page >= inbox.items.length && inbox.hasMore) await inbox.load(more: true);
      if (!gate.open || !identical(session, gate.session) || !c.mounted || !_front(c)) return true;
      if (_offset + page < inbox.items.length) _offset += page;
    } else {
      _offset = (_offset - page).clamp(0, inbox.items.length);
    }
    shell.redraw();
    return true;
  }
}
