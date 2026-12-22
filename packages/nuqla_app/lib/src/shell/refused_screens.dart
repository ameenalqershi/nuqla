import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'fitted_text.dart';
import 'screen_feature.dart';
import 'screen_shell.dart';

/// The original control 50, for an action the role does not allow, and 51, for
/// a save that lost to someone else's.
final class RefusedScreens extends ScreenFeature {
  const RefusedScreens(this.shell, {required this.showsRole});

  final ScreenShell shell;

  /// Whether this person may open the roles.
  final bool Function() showsRole;

  /// Pages that only confirm or answer a change; the record is below them.
  static const _above = {'/screen/48', '/screen/51'};

  @override
  Widget? value(String key, Text original) => key == 'denied-note'
      ? fittedText(original, '${shell.denial ?? 'هذا الإجراء خارج صلاحياتك'}. تواصل مع مسؤول النظام إن احتجت إليه.')
      : null;

  @override
  Set<int>? get pressScreens => const {50, 51};

  @override
  bool? activate(BuildContext c, int screen, ScreenAction action) {
    final nav = Navigator.of(c);
    if (screen == 50) {
      if (action.target != 44) {
        nav.pop();
      } else if (showsRole()) {
        shell.go(c, 23, replace: true);
      } else {
        shell.notice(c, 'أدوار الموظفين يعرضها مسؤول النظام فقط');
      }
      return true;
    }
    nav.popUntil((r) => r.isFirst || !_above.contains(r.settings.name));
    String? name;
    nav.popUntil((r) {
      name = r.settings.name;
      return true;
    });
    // The record opens again with what the server holds now.
    if (action.target == 25 && name != null) nav.pushReplacementNamed(name!);
    return true;
  }
}
