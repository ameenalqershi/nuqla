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
  Future<bool>? _check;
  BuildContext? _asker;
  bool get running => _check != null;

  /// True when nothing is left to check and a new action may start from here.
  ///
  /// One screen asks once. A screen opened while the one before it still waits takes over
  /// that check; otherwise nobody would tell it the answer and it would stay empty.
  Future<bool> clear(BuildContext c) async {
    if (!required()) return true;
    final asker = _asker;
    if (!shell.here(c) || asker != null && (identical(asker, c) || shell.here(asker))) return false;
    _asker = c;
    final check = _check ??= recover();
    try {
      final done = await check;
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
      if (identical(_check, check)) _check = null;
      if (identical(_asker, c)) _asker = null;
    }
  }
}
