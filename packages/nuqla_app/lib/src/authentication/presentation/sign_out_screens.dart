import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';

/// Signing out from the original rider 10 and 31, captain 20 and control 1.
final class SignOutScreens extends ScreenFeature {
  SignOutScreens(this.shell, {this.beforeSignOut});

  final ScreenShell shell;

  /// Drops private data at once, before the server answers.
  final VoidCallback? beforeSignOut;

  static const _rows = {
    ('rider', 10): ('الخصوصية والأمان — تسجيل الخروج', Rect.fromLTWH(20, 525, 350, 65)),
    ('captain', 20): ('تسجيل الخروج', Rect.fromLTWH(20, 343, 350, 65)),
    ('control', 1): ('إدارة الجلسة وتسجيل الخروج', Rect.fromLTWH(20, 52, 350, 44)),
  };

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => [
    ...shown,
    if (_rows[(shell.role, screen.number)] case (final label, final rect))
      ScreenAction('design-logout', label, rect, null),
  ];

  @override
  bool longPress(BuildContext c, int screen, ScreenAction action) {
    final asked =
        shell.auth.session != null &&
        (shell.role == 'rider' && screen == 31 && action.target == 8 || shell.role == 'control' && screen == 1);
    if (asked) _confirm(c);
    return asked;
  }

  @override
  Set<int>? get pressScreens => const {1, 20, 31};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (action.id != 'design-logout') return null;
    await _confirm(c);
    return true;
  }

  Future<void> _confirm(BuildContext c) async {
    final yes = await showDialog<bool>(
      context: c,
      builder: (ctx) => AlertDialog(
        title: const Text('تسجيل الخروج؟'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('إلغاء')),
          TextButton(onPressed: () => Navigator.pop(ctx, true), child: const Text('تسجيل الخروج')),
        ],
      ),
    );
    if (yes == true) {
      beforeSignOut?.call();
      await shell.auth.logout();
    }
  }
}
