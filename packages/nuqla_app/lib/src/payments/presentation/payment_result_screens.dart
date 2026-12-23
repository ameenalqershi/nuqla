import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../money_desk.dart';
import '../payment_text.dart';
import 'payment_journey.dart';

/// What became of a payment, on the original rider 43, 44 and 45, and its slip on 60.
final class PaymentResultScreens extends ScreenFeature {
  PaymentResultScreens(this.shell, this.desk, this.journey, {required this.interval});

  final ScreenShell shell;
  final RiderMoney desk;
  final PaymentJourney journey;

  /// The pause between two questions about a payment in progress.
  final Duration interval;
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 45) desk.unwatch();
    if (screen == 45) {
      desk.watch(interval, () {
        if (c.mounted && shell.here(c)) journey.finish(c);
      }, reading: shell.background);
    }
    if (screen == 60) _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (!await desk.loadReceipt() && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
  }

  static bool _owns(String key) =>
      const ['epay-result-', 'epay-failed-', 'epay-done-', 'epay-slip-'].any(key.startsWith);

  @override
  Widget? value(String key, Text original) => _owns(key) ? fittedText(original, _text(key)) : null;

  String _text(String key) {
    final p = desk.payment, r = desk.receipt;
    return switch (key) {
      'epay-result-reference' => p == null ? '—' : 'المرجع: ${p.reference}',
      'epay-failed-note' => paymentFailure(p?.failureCode),
      'epay-done-note' =>
        p?.kind == 'fare'
            ? 'دُفعت أجرة رحلتك. تجد التفاصيل في الفاتورة.'
            : 'تم تحديث رصيد محفظتك. راجع العملية في السجل.',
      'epay-done-amount' => p == null ? '—' : moneyText(p.amount),
      'epay-slip-reference' => r?.reference ?? _waiting,
      'epay-slip-amount' => r == null ? _waiting : moneyText(r.total),
      'epay-slip-state' => r == null ? _waiting : paymentState(r.status),
      'epay-slip-provider' => r == null ? _waiting : r.providerName ?? '—',
      'epay-slip-date' => r == null ? _waiting : paymentDay(r.occurredAt),
      _ => '—',
    };
  }

  @override
  Set<int>? get pressScreens => const {43, 44, 45, 60};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    if (a.target == null) return false;
    switch (screen) {
      case 43:
        _again(c);
        return true;
      case 44 when a.target == 60:
        return desk.payment == null;
      case 45 when a.target != 7:
        return _check(c);
      default:
        journey.home(c);
        return true;
    }
  }

  /// Tries the same thing again: the fare of the trip, or the top-up.
  void _again(BuildContext c) {
    if (desk.payment?.kind != 'fare') {
      shell.go(c, 17);
    } else if (desk.trip == null) {
      journey.home(c);
    } else {
      shell.go(c, 22);
    }
  }

  Future<bool> _check(BuildContext c) async {
    final answered = await desk.refresh();
    if (!c.mounted || !shell.here(c)) return true;
    if (!answered) {
      shell.notice(c, desk.error ?? 'تعذر التحقق من العملية');
    } else if (desk.payment?.status == 'pending') {
      shell.notice(c, 'ما زالت العملية قيد المعالجة');
    } else {
      journey.finish(c);
    }
    return true;
  }
}
