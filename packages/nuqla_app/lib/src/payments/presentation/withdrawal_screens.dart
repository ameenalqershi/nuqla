import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/money_text.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../payment_control_text.dart';
import '../payment_operations.dart';
import '../payment_text.dart';
import 'payment_decision.dart';
import 'payment_review_screens.dart';

/// What captains asked to withdraw, on the original control 15.
final class WithdrawalScreens extends ScreenFeature {
  WithdrawalScreens(this.shell, this.desk, this.reviews);

  final ScreenShell shell;
  final PaymentOperations desk;
  final PaymentReviewScreens reviews;

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 15 && desk.canWithdraw ? desk.loadWithdrawals() : null;

  @override
  void enter(BuildContext c, int screen) {
    if (screen == 15 && desk.canWithdraw) _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (!await desk.loadWithdrawals() && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
  }

  @override
  Widget? value(String key, Text original) => key == 'settle-withdrawals-state' ? fittedText(original, _state) : null;

  String get _state => !desk.canWithdraw
      ? 'خارج صلاحياتك'
      : desk.withdrawals == null
      ? (desk.busy ? 'جارٍ التحميل' : 'غير متاح')
      : switch (desk.withdrawals!.where((w) => w.status == 'pending').length) {
          0 => 'لا توجد طلبات معلقة',
          final n => 'بانتظار الاعتماد: $n',
        };

  @override
  Set<int>? get pressScreens => const {15};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    if (a.target == null || a.id != 'control-15-fig-19:2292') return null;
    if (desk.canWithdraw) return _choose(c);
    shell.denied(c, 'هذا الإجراء خارج صلاحياتك');
    return true;
  }

  Future<bool> _choose(BuildContext c) async {
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    final done = await desk.loadWithdrawals();
    if (!c.mounted || !shell.here(c)) return true;
    if (!done) {
      shell.notice(c, desk.error ?? 'طلبات السحب غير متاحة');
      return true;
    }
    final rows = [
      ...desk.withdrawals!.where((w) => w.status == 'pending'),
      ...desk.withdrawals!.where((w) => w.status != 'pending'),
    ];
    if (rows.isEmpty) {
      shell.notice(c, 'لا توجد طلبات سحب بعد');
      return true;
    }
    final w = await chooseFrom(c, 'طلبات السحب', [
      for (final w in rows)
        (
          w,
          '${w.captainName ?? 'كابتن دون اسم'} • ${moneyText(w.amount)} • ${w.providerName ?? '—'} \u2066${w.maskedAccount ?? ''}\u2069 • ${withdrawalState(w.status)}',
        ),
    ]);
    if (w == null || !c.mounted || !shell.here(c)) return true;
    if (w.status != 'pending') {
      shell.notice(c, '${withdrawalState(w.status)}. لا إجراء متبقٍ');
      return true;
    }
    if (!desk.may('fin-01.decideWithdrawal')) {
      shell.denied(c, 'هذا الإجراء خارج صلاحياتك');
      return true;
    }
    final answer = await choosePaymentDecision(
      c,
      'طلب ${w.captainName ?? 'الكابتن'}',
      'اعتماد التحويل',
      withdrawalRejections,
    );
    if (answer == null || !c.mounted || !shell.here(c)) return true;
    final no = answer.isEmpty ? null : answer;
    desk.withdrawal = w;
    reviews.prepare((
      title: no == null ? 'اعتماد سحب' : 'رفض سحب',
      reference: '${isolated('#${w.referenceNumber}')} • ${w.captainName ?? 'كابتن'}',
      amount: moneyText(w.amount),
      reason: no == null
          ? 'إلى ${w.providerName ?? '—'} \u2066${w.maskedAccount ?? ''}\u2069'
          : withdrawalRejections[no]!,
      back: 15,
      run: () => desk.decideWithdrawal(no),
      done: no == null ? 'بدأ تحويل المبلغ إلى الكابتن' : 'رُفض الطلب وعاد المبلغ إلى محفظة الكابتن',
    ));
    shell.go(c, 48);
    return true;
  }
}
