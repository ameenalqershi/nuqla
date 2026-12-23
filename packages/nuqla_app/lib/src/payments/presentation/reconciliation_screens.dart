import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/money_text.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../payment_control_text.dart';
import '../payment_operations.dart';
import 'payment_review_screens.dart';

/// What the provider counted against what the service counted, on the original control 43.
final class ReconciliationScreens extends ScreenFeature {
  ReconciliationScreens(this.shell, this.desk, this.reviews);

  final ScreenShell shell;
  final PaymentOperations desk;
  final PaymentReviewScreens reviews;

  @override
  Widget? value(String key, Text original) => key.startsWith('epay-match-') ? fittedText(original, _text(key)) : null;

  String _text(String key) {
    final m = desk.match;
    return switch (key) {
      'epay-match-provider' => m?.providerName ?? '—',
      'epay-match-internal' => m?.internalReference ?? '—',
      'epay-match-external' => m?.providerReference ?? '—',
      'epay-match-amount' => m == null ? '—' : moneyText(m.internalAmount),
      'epay-match-provider-amount' => m == null ? '—' : moneyText(m.providerAmount),
      'epay-match-state' => m == null ? '—' : reconciliationState(m.status),
      _ => '—',
    };
  }

  @override
  Set<int>? get pressScreens => const {15, 43};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    if (a.target == null) return null;
    // Without this permission the finance board explains the difference instead.
    if (screen == 15) return a.target == 43 && desk.canMatch ? choose(c, null) : null;
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    bool say(String text) {
      if (c.mounted && shell.here(c)) shell.notice(c, text);
      return true;
    }

    final m = desk.match;
    if (m == null) return true;
    if (m.status == 'approved') return say('اعتُمدت هذه المطابقة من قبل');
    if (m.status != 'matched') return say('المبلغان مختلفان. راجع مزود الدفع قبل الاعتماد');
    if (!desk.may('fin-01.decideReconciliation')) return shell.denied(c, 'هذا الإجراء خارج صلاحياتك');
    reviews.prepare((
      title: 'اعتماد مطابقة',
      reference: isolated(m.internalReference),
      amount: moneyText(m.internalAmount),
      reason: 'المبلغان متطابقان لدى ${m.providerName}',
      back: 43,
      run: desk.approveMatch,
      done: 'اعتُمدت المطابقة',
    ));
    return false;
  }

  /// Opens one match, of every provider or only of [provider].
  Future<bool> choose(BuildContext c, String? provider) async {
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    final all = await desk.matches();
    if (!c.mounted || !shell.here(c)) return true;
    final rows = [
      for (final m in all ?? const <Reconciliation>[])
        if (provider == null || m.providerName == provider) m,
    ];
    if (rows.isEmpty) {
      shell.notice(c, all == null ? desk.error ?? 'المطابقة غير متاحة' : 'لا توجد عمليات لدى المزود للمطابقة');
      return true;
    }
    final m = await chooseFrom(c, 'مطابقة المدفوعات', [
      for (final m in rows)
        (
          m,
          '${m.providerName} • ${moneyText(m.internalAmount)} • ${isolated(m.internalReference)} • ${reconciliationState(m.status)}',
        ),
    ]);
    if (m == null || !c.mounted || !shell.here(c)) return true;
    desk.match = m;
    desk.tell();
    shell.go(c, 43);
    return true;
  }
}
