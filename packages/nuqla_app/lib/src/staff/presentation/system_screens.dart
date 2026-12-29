import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/arabic_count.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../system_controller.dart';

/// The state of the service on the original control 47, and the security of
/// staff accounts on 66.
final class SystemScreens extends ScreenFeature {
  SystemScreens(this.shell, this.system);

  final ScreenShell shell;
  final SystemController system;

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('system-') && !key.startsWith('security-')) return null;
    final x = system, waiting = x.busy ? 'جارٍ التحميل' : 'غير متاح';
    if (key.startsWith('system-dot-')) {
      final s = x.status;
      return Text(
        original.data ?? '',
        textDirection: original.textDirection,
        textAlign: original.textAlign,
        style: original.style?.copyWith(
          color: switch (s == null ? null : systemLevel(s, key.substring(11))) {
            'healthy' => null,
            'degraded' => const Color(0xFFE09A1A),
            'unavailable' => const Color(0xFFD64545),
            _ => const Color(0xFF9AAAB5),
          },
        ),
      );
    }
    if (key.startsWith('system-'))
      return slotText(original, x.status == null ? waiting : systemText(x.status!, key.substring(7)));
    final p = x.policy;
    return slotText(
      original,
      p == null
          ? waiting
          : switch (key) {
              'security-mfa' => p.staffMfaRequired ? 'إلزامية لكل الموظفين' : 'غير مفعلة',
              'security-session' => _minutesText(x.sessionMinutes!),
              'security-attempts' => '${x.attempts}',
              'security-approval' => p.financialApprovalRequired ? 'مطلوب' : 'غير مطلوب',
              _ => '—',
            },
    );
  }

  static String _minutesText(int m) =>
      m % 60 == 0 ? countedText(m ~/ 60, 'ساعة') : countedText(m, 'دقيقة');

  static const _rows = [
    ('mfa', 'المصادقة الثنائية'),
    ('session', 'انتهاء الجلسة'),
    ('attempts', 'حد محاولات الدخول'),
    ('approval', 'اعتماد العمليات المالية'),
  ];

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => screen.number != 66
      ? shown
      : [
          ...shown,
          for (final (i, (id, label)) in _rows.indexed)
            ScreenAction('security-$id', label, Rect.fromLTWH(20, 126.0 + i * 91, 350, 75), 66),
        ];

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 47 ? system.loadStatus() : null;

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 47 || screen == 66) unawaited(_load(context, screen == 47 ? system.loadStatus : system.loadPolicy));
  }

  Future<void> _load(BuildContext c, Future<bool> Function() read) async {
    if (!await read() && shell.here(c)) shell.notice(c, system.error ?? 'ليست لديك صلاحية عرض هذه الشاشة');
  }

  @override
  Set<int>? get pressScreens => const {25, 26, 49, 66};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final x = system, t = action.target;
    if (t == null) return null;
    if (screen == 49 && x.saved) {
      x.seen();
      Navigator.of(c).pop();
      return true;
    }
    if (screen == 26 && t == 25 || screen == 25 && (t == 47 || t == 66)) return false;
    if (screen != 66) return null;
    await _change(c, action.id);
    return true;
  }

  Future<void> _change(BuildContext c, String id) async {
    final x = system;
    if (x.busy) return;
    if (x.policy == null) {
      await x.loadPolicy();
      if (x.policy == null && shell.here(c)) shell.notice(c, x.error ?? 'ليست لديك صلاحية عرض سياسة الأمان');
      return;
    }
    if (id == 'security-mfa') return shell.notice(c, 'المصادقة الثنائية إلزامية ولا يمكن إيقافها');
    if (id == 'security-approval') return shell.notice(c, 'اعتماد العمليات المالية من شخص ثانٍ إلزامي ولا يمكن إيقافه');
    if (!x.canEdit) return shell.notice(c, 'ليست لديك صلاحية تعديل سياسة الأمان');
    if (id == 'security-session') {
      final choices = {15, 30, 60, 120, 240, 480, x.sessionMinutes!}.toList()..sort();
      final value = await chooseFrom(c, 'انتهاء الجلسة دون استخدام', [for (final m in choices) (m, _minutesText(m))]);
      if (value != null) x.choose(minutes: value);
    } else if (id == 'security-attempts') {
      final value = await chooseFrom(c, 'حد محاولات الدخول', [for (var n = 3; n <= 10; n++) (n, '$n')]);
      if (value != null) x.choose(tries: value);
    } else {
      await _save(c);
    }
  }

  Future<void> _save(BuildContext c) async {
    final x = system;
    final before = x.policy!;
    if (!x.changed) {
      shell.notice(c, 'لم تتغير أي قيمة');
      return;
    }
    final answer = await confirmChange(
      c,
      'مراجعة سياسة الأمان',
      [
        if (x.sessionMinutes != before.sessionMinutes)
          'انتهاء الجلسة: من ${_minutesText(before.sessionMinutes)} إلى ${_minutesText(x.sessionMinutes!)}',
        if (x.attempts != before.maxLoginAttempts) 'محاولات الدخول: من ${before.maxLoginAttempts} إلى ${x.attempts}',
        'تسري على كل الموظفين في كل المدن',
      ],
      const [('save', 'حفظ السياسة')],
    );
    if (answer == null || !shell.here(c) || !identical(x.policy, before)) return;
    final done = await x.save();
    if (!shell.here(c)) return;
    if (!done) {
      shell.notice(c, x.error ?? 'تعذر حفظ السياسة');
      return;
    }
    Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name != '/screen/66');
    shell.go(c, 49);
    return;
  }
}
