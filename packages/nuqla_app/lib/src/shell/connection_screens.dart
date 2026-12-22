import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../network/connection_watch.dart';
import '../shared/arabic_count.dart';
import '../shared/app_clock.dart';
import 'screen_feature.dart';
import 'screen_shell.dart';
import 'slot_text.dart';

/// The original rider 46 and captain 22, shown when the connection is lost on a
/// screen that must stay current. They close by themselves once it is back.
final class ConnectionScreens extends ScreenFeature {
  ConnectionScreens(
    this.shell,
    this.connection, {
    required this.page,
    required this.covers,
    required this.ping,
    this.keepsTrip,
  }) {
    connection.addListener(_changed);
  }

  final ScreenShell shell;
  final ConnectionWatch connection;

  /// The screen that says so, and the ones it may cover.
  final int page;
  final Set<int> covers;
  final Future<void> Function() ping;

  /// Whether a running trip is kept on the phone; null when the page has no place to say it.
  final bool Function()? keepsTrip;

  (BuildContext, int)? _front;
  BuildContext? _page;

  /// Closed by hand: not shown again before the connection returned once.
  bool _dismissed = false;
  bool _trying = false;
  Timer? _timer;

  void _changed() {
    if (shell.disposed) return;
    if (!connection.lost) {
      _dismissed = false;
      _timer?.cancel();
      final page = _page;
      _page = null;
      if (page != null && shell.here(page)) {
        shell.notice(page, 'عاد الاتصال');
        Navigator.of(page).pop();
      }
      return;
    }
    if (_front case (final c, final screen)
        when !_dismissed && covers.contains(screen) && shell.here(c) && FocusManager.instance.primaryFocus?.context?.widget is! EditableText) {
      shell.go(c, page);
    }
  }

  @override
  void enter(BuildContext context, int screen) {
    _front = (context, screen);
    if (screen != page) return;
    _page = context;
    _timer?.cancel();
    _timer = Timer.periodic(const Duration(seconds: 5), (timer) {
      if (shell.disposed || !context.mounted) return timer.cancel();
      if (shell.here(context)) unawaited(_try());
    });
  }

  @override
  void resume(BuildContext context, int screen) => _front = (context, screen);

  Future<void> _try() async {
    if (_trying) return;
    _trying = true;
    try {
      await ping();
    } catch (_) {
      // The watch counts it.
    } finally {
      _trying = false;
      shell.redraw();
    }
  }

  @override
  Widget? value(String key, Text original) => switch (key) {
    'sync-last' => slotText(original, _last),
    'sync-trip' => slotText(original, keepsTrip?.call() == true ? 'محفوظة على هاتفك' : 'لا توجد رحلة جارية'),
    _ => null,
  };

  String get _last {
    final at = connection.answeredAt;
    if (at == null) return 'لم تتم بعد';
    final minutes = appClock.now().difference(at).inMinutes;
    return minutes < 1 ? 'منذ أقل من دقيقة' : 'منذ ${countedText(minutes, 'دقيقة')}';
  }

  @override
  Set<int>? get pressScreens => {page};

  @override
  Future<bool?> activate(BuildContext context, int screen, ScreenAction action) async {
    // The drawn main button tries again; the others go back to the last known state.
    if (action.id != 'rider-46-fig-32:2582' && action.id != 'captain-22-fig-32:2774') {
      _dismissed = connection.lost;
      _page = null;
      Navigator.of(context).pop();
      return true;
    }
    await _try();
    if (!context.mounted || !shell.here(context)) return true;
    if (connection.lost) {
      shell.notice(context, 'لا يزال الاتصال مقطوعًا. سنعيد المحاولة تلقائيًا');
    } else if (_page != null) {
      _page = null;
      Navigator.of(context).pop();
    }
    return true;
  }

  @override
  void dispose() {
    _timer?.cancel();
    connection.removeListener(_changed);
  }
}
