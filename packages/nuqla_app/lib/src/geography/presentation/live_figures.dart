import 'dart:async';
import 'package:flutter/widgets.dart';
import '../../shell/screen_shell.dart';

/// Reads live figures again and again while their screen is in front.
final class LiveFigures {
  LiveFigures(this.shell, {required this.error, this.refresh = const Duration(seconds: 30)});

  final ScreenShell shell;

  /// Why the last reading failed.
  final String? Function() error;
  final Duration refresh;
  Timer? _timer;

  void watch(BuildContext c, Future<bool> Function() load) {
    _timer?.cancel();
    () async {
      if (!await load() && c.mounted && shell.here(c) && error() != null) shell.notice(c, error()!);
    }();
    _timer = Timer.periodic(refresh, (timer) {
      if (!c.mounted) {
        timer.cancel();
        return;
      }
      if (shell.here(c)) unawaited(shell.background(load()));
    });
  }

  void dispose() => _timer?.cancel();
}
