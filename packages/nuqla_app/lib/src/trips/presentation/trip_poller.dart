import 'dart:async';
import 'package:flutter/widgets.dart';
import '../../shell/app_foreground.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';

/// Reads the running trip again at a fixed interval. One read at a time, only
/// on the original journey screens and in the foreground. An overlay or a
/// command in progress owns its own state.
final class TripPoller extends ScreenFeature {
  TripPoller(
    this.shell, {
    required this.interval,
    required this.foreground,
    required this.screens,
    required this.paused,
    required this.poll,
  }) {
    foreground.onChange(_foregroundChanged);
  }

  final ScreenShell shell;
  final Duration interval;
  final AppForeground foreground;
  final Set<int> screens;
  final bool Function(int screen) paused;

  /// Reads once and follows the new state; [current] turns false as soon as the
  /// answer no longer belongs to the screen in front.
  final Future<void> Function(BuildContext, int screen, bool Function() current) poll;

  final _routes = <BuildContext, int>{};
  Timer? _timer;
  bool _polling = false;
  int _epoch = 0;

  @override
  void enter(BuildContext context, int screen) {
    if (!screens.contains(screen)) return;
    _routes[context] = screen;
    _routes.removeWhere((c, _) => !c.mounted);
    if (_timer == null) _schedule();
  }

  void _stop() {
    _timer?.cancel();
    _timer = null;
  }

  void _schedule({bool immediately = false}) {
    _stop();
    if (shell.disposed || !foreground.active || _routes.isEmpty) return;
    final epoch = _epoch;
    _timer = Timer(immediately ? Duration.zero : interval, () async {
      try {
        await _poll();
      } finally {
        if (!shell.disposed && epoch == _epoch && foreground.active) _schedule();
      }
    });
  }

  void _foregroundChanged(bool active) {
    if (shell.disposed) return;
    ++_epoch;
    if (!active) shell.redraw();
    _stop();
    if (!active) return;
    // A lifecycle callback can precede restoration of the Navigator's current
    // route. Resolve the route after the first resumed frame.
    final epoch = _epoch;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!shell.disposed && foreground.active && epoch == _epoch) _schedule(immediately: true);
    });
    WidgetsBinding.instance.ensureVisualUpdate();
  }

  Future<void> _poll() async {
    if (shell.disposed || !foreground.active || _polling || shell.auth.busy) return;
    _routes.removeWhere((c, _) => !c.mounted);
    if (_routes.isEmpty) return _stop();
    final active = _routes.entries.where((e) => shell.here(e.key)).firstOrNull, session = shell.auth.session;
    if (active == null || session == null || paused(active.value)) return;
    final MapEntry(key: c, value: screen) = active;
    final epoch = _epoch;
    _polling = true;
    try {
      final read = poll(
        c,
        screen,
        () => foreground.active && epoch == _epoch && shell.here(c) && identical(shell.auth.session, session),
      );
      unawaited(shell.background(read));
      await read;
    } finally {
      _polling = false;
    }
  }

  @override
  void dispose() {
    ++_epoch;
    _stop();
    _routes.clear();
  }
}
