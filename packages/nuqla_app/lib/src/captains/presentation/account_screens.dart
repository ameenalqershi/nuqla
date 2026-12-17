import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../captain_account_controller.dart';
import '../control_captains_controller.dart';

/// Suspending and restoring a captain or a customer on the original control 39
/// and 48.
final class AccountScreens extends ScreenFeature {
  AccountScreens(this.shell, this.account, {this.captains, this.onCustomerChanged, this.hasAudit = false});

  final ScreenShell shell;

  /// Null while accounts are not changed here.
  final CaptainAccountController? account;
  final ControlCaptainsController? captains;

  /// The customer's page shows the new state when staff return to it.
  final void Function(String id)? onCustomerChanged;
  final bool hasAudit;

  @override
  Widget? value(String key, Text original) {
    if (key == 'control-account-notes' && account?.target != null) {
      return shell.input(key, original, length: 500, enabled: !account!.busy);
    }
    return key.startsWith('control-account-') || key.startsWith('control-confirm-')
        ? slotText(original, _text(key))
        : null;
  }

  String _text(String key) {
    final x = account, c = x?.target, rider = c?.role == 'rider';
    final period = c == null
        ? '—'
        : x!.restoring
        ? 'فورًا'
        : suspensionPeriods[x.period]?.$1 ?? (x.period == 'open' ? 'حتى إعادة التفعيل' : 'اختر المدة');
    return switch (key) {
      'control-account-title' =>
        '${c != null && x!.restoring ? 'إعادة تفعيل حساب' : 'تعليق حساب'} ${rider ? 'العميل' : 'الكابتن'}',
      'control-account-role' => rider ? 'العميل' : 'الكابتن',
      'control-account-captain' => c?.name ?? 'الحساب غير متاح',
      'control-account-reason' =>
        c == null
            ? '—'
            : x!.restoring
            ? 'اكتملت المراجعة'
            : x.reasons[x.reason] ?? 'اختر السبب',
      'control-account-period' || 'control-confirm-amount' => period,
      'control-confirm-operation' =>
        c == null
            ? 'لا يوجد إجراء للمراجعة'
            : x!.busy
            ? 'جارٍ التنفيذ'
            : '${x.restoring ? 'إعادة تفعيل' : 'تعليق حساب'} ${rider ? 'عميل' : 'كابتن'}',
      'control-confirm-reference' => c?.name ?? '—',
      'control-confirm-amount-label' => 'المدة',
      'control-confirm-reason' =>
        c == null
            ? '—'
            : x!.restoring
            ? 'اكتملت المراجعة'
            : x.reasons[x.reason] ?? '—',
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) =>
      screen.number != 39 || account?.target == null || account!.restoring
      ? shown
      : [
          ...shown,
          const ScreenAction('control-39-reason', 'السبب', Rect.fromLTWH(20, 218, 350, 75), 39),
          const ScreenAction('control-39-period', 'المدة', Rect.fromLTWH(20, 310, 350, 75), 39),
        ];

  @override
  Set<int>? get pressScreens => const {39, 48, 55};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final x = account, t = action.target;
    if (x == null || t == null) return null;
    if (screen == 55 && t == 24 && !hasAudit) {
      shell.notice(c, 'سجل التدقيق غير متاح');
      return true;
    }
    return screen == 39 || screen == 48 ? _decide(c, x, screen, action) : null;
  }

  Future<bool> _decide(BuildContext c, CaptainAccountController x, int screen, ScreenAction action) async {
    final target = x.target;
    if (x.busy || target == null) return true;
    if (action.id == 'control-39-reason') {
      final value = await chooseFrom(c, 'سبب التعليق', [for (final e in x.reasons.entries) (e.key, e.value)]);
      if (value != null) x.chooseReason(value);
      return true;
    }
    if (action.id == 'control-39-period') {
      final value = await chooseFrom(c, 'مدة التعليق', [
        for (final e in suspensionPeriods.entries) (e.key, e.value.$1),
        ('open', 'حتى إعادة التفعيل'),
      ]);
      if (value != null) x.choosePeriod(value);
      return true;
    }
    if (screen == 39) {
      if (!x.ready) {
        shell.notice(c, 'اختر السبب والمدة');
        return true;
      }
      x.review(shell.text('control-account-notes'));
      return false;
    }
    final result = await x.submit();
    if (!shell.here(c)) return true;
    if (!result) {
      shell.notice(c, x.error ?? 'تعذر تنفيذ الإجراء');
      return true;
    }
    shell.field('control-account-notes').clear();
    if (x.captain case final captain?) captains?.replaceSelected(captain);
    if (target.role == 'rider') onCustomerChanged?.call(target.id);
    final navigator = Navigator.of(c), origin = target.role == 'rider' ? 10 : 7;
    navigator.popUntil((r) => r.isFirst || r.settings.name == '/screen/$origin');
    unawaited(navigator.pushNamed('/screen/55'));
    return true;
  }
}
