import 'dart:async';
import 'package:flutter/widgets.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/session_gate.dart';

/// Says on any open screen that a notice has just arrived. The inbox keeps it;
/// what waited there before the app was opened is not announced again.
final class NoticeWatch extends ScreenFeature {
  NoticeWatch(this.shell, this.client, SessionGate gate, {this.inbox, this.journey = const {}, this.onAccess}) {
    gate.follow((_) => _newest = null);
  }

  final ScreenShell shell;
  final NuqlaClient Function(Session) client;

  /// The screen that lists the notices themselves.
  final int? inbox;

  /// The screens that show every step of the running trip.
  final Set<int> journey;

  /// Staff may do more, or less, than when they signed in.
  final Future<void> Function()? onAccess;

  /// When the newest notice seen so far was written; null before the first look.
  DateTime? _newest;

  static const _longest = 140;

  bool _starting = false;

  /// The page that asked was gone when the answer came, so nothing was said yet.
  bool _missed = false;

  /// The page in front, which may be another one when the answer comes.
  (BuildContext, int)? _front;

  /// The first page of an app that refreshes itself looks at once: what arrives from now on is new.
  @override
  void enter(BuildContext context, int screen) {
    _front = (context, screen);
    // The inbox reads the notices itself.
    if (shell.refreshEvery == null || screen == inbox || _newest != null && !_missed || _starting) return;
    _missed = false;
    final look = refresh(context, screen);
    if (look == null) return;
    _starting = true;
    unawaited(look.whenComplete(() => _starting = false));
  }

  @override
  void resume(BuildContext context, int screen) => _front = (context, screen);

  @override
  Future<void>? refresh(BuildContext context, int screen) => switch (shell.auth.session) {
    final session? => _look(context, screen, session),
    null => null,
  };

  Future<void> _look(BuildContext c, int screen, Session session) async {
    final List<Notice> last;
    try {
      last = (await client(session).listNotifications(limit: 5)).items;
    } catch (_) {
      return; // The next look asks again.
    }
    if (!identical(session, shell.auth.session)) return;
    if (!c.mounted || !shell.here(c)) {
      // The news may open another page by itself at this very moment: it is said there.
      // One that arrives under an open sheet waits until the screen is free.
      if (_front case (final now, final number) when now != c && now.mounted && shell.here(now)) return _look(now, number, session);
      _missed = true;
      return;
    }
    final before = _newest;
    _newest = last.fold(before ?? DateTime.utc(0), (a, n) => n.createdAt.isAfter(a!) ? n.createdAt : a);
    if (before == null) return;
    if (last.any((n) => n.kind == 'access' && n.createdAt.isAfter(before))) await onAccess?.call();
    if (!c.mounted || screen == inbox) return;
    final fresh = [
      for (final n in last)
        if (n.readAt == null && n.createdAt.isAfter(before) && !(n.kind == 'trip' && journey.contains(screen))) n,
    ];
    if (fresh.isEmpty) return;
    final first = fresh.first, whole = '${first.title}: ${first.body}';
    shell.notice(c, whole.length > _longest ? first.title : whole);
  }
}
