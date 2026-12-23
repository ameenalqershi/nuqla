import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../payment_operations.dart';
import '../payment_text.dart';

/// The payment gateways and their switch, on the original control 74.
final class PaymentGatewayScreens extends ScreenFeature {
  PaymentGatewayScreens(this.shell, this.desk);

  final ScreenShell shell;
  final PaymentOperations desk;

  @override
  Widget? value(String key, Text original) => key.startsWith('epay-switch-') ? fittedText(original, _text(key)) : null;

  String _text(String key) {
    final g = desk.gate;
    return switch (key) {
      'epay-switch-name' => g?.name ?? '—',
      'epay-switch-state' =>
        g == null
            ? '—'
            : !g.enabled
            ? 'متوقفة'
            : g.status == 'available'
            ? 'متاحة'
            : g.status == 'degraded'
            ? 'متاحة، ونسبة نجاحها منخفضة'
            : 'غير متاحة',
      'epay-switch-mode' =>
        g == null
            ? '—'
            : g.mode == 'sandbox'
            ? 'تجريبي: لا أموال حقيقية'
            : 'إنتاج',
      'epay-switch-last' =>
        g == null
            ? '—'
            : g.lastReconciledAt == null
            ? 'لم تُعتمد بعد'
            : paymentDay(g.lastReconciledAt!),
      'epay-switch-rate' => g == null ? '—' : '${(g.successBasisPoints / 100).toStringAsFixed(1)}%',
      _ => '—',
    };
  }

  @override
  Set<int>? get pressScreens => const {25, 74};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    if (a.target == null || screen == 25 && a.target != 74) return null;
    bool say(String text) {
      if (c.mounted && shell.here(c)) shell.notice(c, text);
      return true;
    }

    if (screen == 25) return desk.canGate ? _choose(c) : shell.denied(c, 'هذا الإجراء خارج صلاحياتك');
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    final g = desk.gate;
    if (g == null) return true;
    if (!desk.may('pay-02.updatePaymentProvider')) return shell.denied(c, 'هذا الإجراء خارج صلاحياتك');
    final answer = await confirmChange(
      c,
      g.enabled ? 'إيقاف ${g.name}' : 'تشغيل ${g.name}',
      [
        g.enabled
            ? 'لن يستطيع أحد بدء عملية جديدة عبر هذه البوابة. العمليات الجارية تكتمل.'
            : 'تظهر البوابة للراكب والكابتن من جديد.',
      ],
      [('switch', g.enabled ? 'إيقاف' : 'تشغيل')],
    );
    if (answer == null || !c.mounted || !shell.here(c)) return true;
    return say(
      await desk.switchGate()
          ? desk.gate!.enabled
                ? 'البوابة تعمل الآن'
                : 'أُوقفت البوابة'
          : desk.error ?? 'تعذر تغيير البوابة',
    );
  }

  Future<bool> _choose(BuildContext c) async {
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    final rows = await desk.gates();
    if (!c.mounted || !shell.here(c)) return true;
    if (rows == null || rows.isEmpty) {
      shell.notice(c, desk.error ?? 'لا توجد بوابات دفع');
      return true;
    }
    final g = await chooseFrom(c, 'بوابات الدفع', [
      for (final g in rows) (g, '${g.name} • ${g.enabled ? 'تعمل' : 'متوقفة'}'),
    ]);
    if (g == null || !c.mounted || !shell.here(c)) return true;
    desk.gate = g;
    desk.tell();
    shell.go(c, 74);
    return true;
  }
}
