import 'dart:async';
import 'package:flutter/widgets.dart';
import '../network/last_answers.dart';
import 'app_foreground.dart';
import 'screen_shell.dart';

/// Reads the screen in front again while it stays open, so what another person
/// did arrives by itself. Nothing on the screen moves until the new state is
/// complete, and a press, typing or an open sheet always comes first.
final class QuietRefresh {
  QuietRefresh(this.shell, this.foreground, {required this.interval, required this.reads}) {
    foreground.onChange(_foregroundChanged);
  }

  final ScreenShell shell;
  final AppForeground foreground;
  final Duration interval;

  /// What the screen in front can read again now.
  final List<Future<void>> Function(BuildContext context, int screen) reads;

  /// Coming back to a screen shows its newest state soon, not after a whole interval.
  static const _soon = Duration(seconds: 1);

  (BuildContext, int)? _front;
  Timer? _timer;
  bool _disposed = false;

  void front(BuildContext context, int screen, {bool again = false}) {
    _front = (context, screen);
    // What an earlier screen was reading must not hold back this one.
    shell
      ..arrived()
      ..showNow();
    _schedule(soon: again);
  }

  /// Something changed under the page in front.
  void soon() => _front == null ? null : _schedule(soon: true);

  void _foregroundChanged(bool active) => active ? _schedule(soon: true) : _timer?.cancel();

  void _schedule({bool soon = false}) {
    _timer?.cancel();
    if (_disposed || !foreground.active) return;
    _timer = Timer(soon && _soon < interval ? _soon : interval, () async {
      try {
        await _refresh();
      } finally {
        if (_timer?.isActive != true) _schedule();
      }
    });
  }

  Future<void> _refresh() async {
    final front = _front;
    if (front == null || shell.busy || shell.reading) return;
    final (context, screen) = front;
    if (!context.mounted || ScreenShell.typing(context) || !shell.here(context) || shell.auth.session == null) return;
    await shell.quietly(() => LastAnswers.quietly(() => Future.wait(reads(context, screen))));
  }

  void dispose() {
    _disposed = true;
    _timer?.cancel();
  }
}
