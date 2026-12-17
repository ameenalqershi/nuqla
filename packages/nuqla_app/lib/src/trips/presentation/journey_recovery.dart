import 'package:flutter/widgets.dart';
import '../../shell/screen_shell.dart';

/// Checks what became of a command whose answer was lost before anything new is
/// started, and returns to the trip it belongs to.
final class JourneyRecovery {
  JourneyRecovery(
    this.shell, {
    required this.required,
    required this.recover,
    required this.error,
    required this.screen,
    this.beforeReturn,
  });

  final ScreenShell shell;
  final bool Function() required;
  final Future<bool> Function() recover;
  final String? Function() error;

  /// The screen of the trip that is still running, if any.
  final int? Function() screen;
  final void Function(BuildContext context)? beforeReturn;
  bool running = false;

  /// True when nothing is left to check and a new action may start from here.
  Future<bool> clear(BuildContext c) async {
    if (!required()) return true;
    if (running || !shell.here(c)) return false;
    running = true;
    try {
      final done = await recover();
      if (!shell.here(c)) return false;
      if (!done) {
        shell.notice(c, error() ?? 'تعذر التحقق من الرحلة السابقة');
        return false;
      }
      final next = screen();
      if (next == null) return true;
      beforeReturn?.call(c);
      shell.go(c, next, replace: true);
      return false;
    } finally {
      running = false;
    }
  }
}
