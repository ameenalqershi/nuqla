import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/money_text.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../risk_desk.dart';
import '../../payments/payment_text.dart';

/// The original control 42, opened from «عمليات مشبوهة» on the safety centre.
final class RiskReviewScreens extends ScreenFeature {
  RiskReviewScreens(this.shell, this.desk);

  final ScreenShell shell;
  final RiskDesk desk;

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 20 && desk.canList ? desk.load() : null;

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 20 && desk.canList) desk.load();
  }

  static String _state(FraudReview r) => switch (r.status) {
    'pending' => 'بانتظار المراجعة',
    'approved' => 'سليمة',
    _ => 'مؤكدة • ${riskReasons[r.reasonCode] ?? 'مخالفة'}',
  };

  @override
  Widget? value(String key, Text original) {
    if (!(key.startsWith('risk-') || key == 'safety-count-fraud')) return null;
    final r = desk.selected;
    return fittedText(original, switch (key) {
      'safety-count-fraud' =>
        !desk.canList
            ? 'خارج صلاحياتك'
            : switch (desk.waiting) {
                null => desk.busy ? 'جارٍ التحميل' : 'غير متاح',
                0 => 'لا شيء للمراجعة',
                final n => '$n للمراجعة',
              },
      'risk-title' => r == null ? 'مراجعة العملية' : 'مراجعة العملية ⁦#${r.reference}⁩',
      'risk-type' => r == null ? '—' : riskAlerts[r.alertType] ?? 'تنبيه آخر',
      'risk-amount' => r == null ? '—' : moneyText(r.amount),
      'risk-account' => r?.accountReference ?? '—',
      'risk-evidence' => r?.evidenceSummary ?? '—',
      'risk-state' =>
        r == null
            ? '—'
            : desk.busy
            ? 'جارٍ الحفظ'
            : _state(r),
      _ => '—',
    });
  }

  @override
  Set<int>? get pressScreens => const {20, 42};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    bool gone() => !c.mounted || !shell.here(c);
    bool say(String text) {
      if (!gone()) shell.notice(c, text);
      return true;
    }

    if (screen == 20 && a.target == 42) {
      if (!desk.canList) return shell.denied(c, 'هذا الإجراء خارج صلاحياتك');
      if (await shell.occupied(c, desk, () => desk.busy)) return true;
      final done = await desk.load();
      if (gone()) return true;
      if (!done) return say(desk.error ?? 'المراجعات غير متاحة');
      if (desk.rows!.isEmpty) return say('لا توجد عمليات مشبوهة');
      final r = await chooseFrom(c, 'عمليات مشبوهة', [
        for (final r in desk.rows!)
          (
            r,
            '${riskAlerts[r.alertType] ?? 'تنبيه آخر'} • ${moneyText(r.amount)} • ${_state(r)} • ${paymentDay(r.createdAt)}',
          ),
      ]);
      if (r == null || gone()) return true;
      desk.selected = r;
      desk.tell();
      shell.go(c, 42);
      return true;
    }
    if (screen != 42 || a.target != 63) return null;
    final r = desk.selected;
    if (r == null || await shell.occupied(c, desk, () => desk.busy)) return true;
    if (r.status != 'pending')
      return say('${_state(r)}. اتُخذ القرار ${r.decidedAt == null ? '' : paymentDay(r.decidedAt!)}');
    if (!desk.canDecide) return shell.denied(c, 'هذا الإجراء خارج صلاحياتك');
    final answer = await chooseFrom(c, 'قرار المراجعة', [
      ('', 'العملية سليمة'),
      for (final e in riskReasons.entries) (e.key, 'تأكيد الاشتباه • ${e.value}'),
    ]);
    if (answer == null || gone()) return true;
    final reason = answer.isEmpty ? null : answer;
    final sure = await confirmChange(
      c,
      'تسجيل القرار',
      [
        reason == null ? 'العملية سليمة' : 'تأكيد الاشتباه: ${riskReasons[reason]}',
        r.evidenceSummary,
        reason == null
            ? 'تُغلق المراجعة.'
            : 'لا يوقف هذا الحساب. لتعليقه افتح ملف ${r.accountRole == 'captain' ? 'الكابتن' : 'العميل'}.',
      ],
      [('save', 'حفظ القرار')],
    );
    if (sure == null || gone()) return true;
    return say(await desk.decide(reason) ? 'سُجل القرار' : desk.error ?? 'تعذر تسجيل القرار');
  }
}
