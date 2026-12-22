import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'fitted_text.dart';
import 'screen_feature.dart';
import 'screen_shell.dart';

/// The original control 55, which names the action that was just carried out.
final class DoneScreens extends ScreenFeature {
  const DoneScreens(this.shell, {required this.hasAudit});

  final ScreenShell shell;

  /// Whether the audit log is part of this app.
  final bool hasAudit;

  @override
  Widget? value(String key, Text original) => switch (key) {
    'done-title' => fittedText(original, shell.done?.title ?? original.data!),
    'done-note' => fittedText(original, shell.done?.note ?? original.data!),
    _ => null,
  };

  @override
  Set<int>? get pressScreens => const {55};

  @override
  bool? activate(BuildContext c, int screen, ScreenAction action) {
    if (action.target != 24) return null;
    if (!hasAudit) shell.notice(c, 'سجل التدقيق غير متاح');
    return !hasAudit;
  }
}
