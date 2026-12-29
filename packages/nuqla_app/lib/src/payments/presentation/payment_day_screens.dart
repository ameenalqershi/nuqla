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
import '../payment_text.dart';
import 'reconciliation_screens.dart';

/// The payments of today, on the original control 16.
final class PaymentDayScreens extends ScreenFeature {
  PaymentDayScreens(this.shell, this.desk, this.matching);

  final ScreenShell shell;
  final PaymentOperations desk;
  final ReconciliationScreens matching;
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';
  List<ProviderPaymentSummary> get _electronic =>
      desk.summary == null ? const [] : desk.summary!.providers.sublist(0, desk.summary!.providers.length - 1);

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 16 ? desk.loadSummary() : null;

  @override
  void enter(BuildContext c, int screen) {
    if (screen == 16) _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (!await desk.loadSummary() && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
  }

  @override
  Widget? value(String key, Text original) => key.startsWith('epay-day-') ? fittedText(original, _text(key)) : null;

  String _text(String key) {
    final s = desk.summary, slot = int.tryParse(key.split('-').last);
    if (key.startsWith('epay-day-name-') || key.startsWith('epay-day-amount-')) {
      final row = slot! < _electronic.length ? _electronic[slot] : null, name = key.startsWith('epay-day-name-');
      if (row == null)
        return slot > 0
            ? ''
            : name
            ? s == null
                  ? _waiting
                  : 'الدفع الإلكتروني'
            : s == null
            ? ''
            : 'لا توجد عمليات اليوم';
      return name ? row.providerName : '${moneyText(row.amount)} • ناجحة';
    }
    return switch (key) {
      'epay-day-cash' => s == null ? _waiting : moneyText(s.providers.last.amount),
      'epay-day-failed' => s == null ? _waiting : 'اليوم: ${s.failedCount}',
      'epay-day-refunds' => s == null ? _waiting : 'بانتظار القرار: ${s.refundCount}',
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> original) => screen.number != 16
      ? original
      : [
          for (final a in original)
            if (_dayRow(a.id) case final i)
              if (i < 0)
                a
              else if (i < _electronic.length)
                ScreenAction(a.id, _electronic[i].providerName, a.rect, a.target, visible: a.visible),
        ];
  static int _dayRow(String id) => const ['control-16-fig-19:2294', 'control-16-fig-19:2296'].indexOf(id);

  @override
  Set<int>? get pressScreens => const {16, 28};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    final t = a.target;
    if (t == null || screen == 28 && t != 16) return null;
    bool say(String text) {
      if (c.mounted && shell.here(c)) shell.notice(c, text);
      return true;
    }

    const denied = 'هذا الإجراء خارج صلاحياتك';
    if (screen == 28) return desk.may('pay-02.getPaymentOperationsSummary') ? false : shell.denied(c, denied);
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    if (t == 17) return desk.canRefund ? false : shell.denied(c, denied);
    if (t == 42) return _failed(c);
    if (a.id == 'control-16-fig-19:2298') return say('النقد يُطابق مع تسويات الكباتن');
    final row = _dayRow(a.id);
    if (row < 0 || row >= _electronic.length) return true;
    return desk.canMatch ? matching.choose(c, _electronic[row].providerName) : shell.denied(c, denied);
  }

  Future<bool> _failed(BuildContext c) async {
    if (!desk.may('pay-02.listPayments')) {
      shell.denied(c, 'هذا الإجراء خارج صلاحياتك');
      return true;
    }
    final done = await desk.loadPayments();
    if (!c.mounted || !shell.here(c)) return true;
    final rows = desk.payments.where((p) => p.status == 'failed').toList();
    if (!done || rows.isEmpty) {
      shell.notice(c, done ? 'لا توجد عمليات فاشلة' : desk.error ?? 'العمليات غير متاحة');
      return true;
    }
    final p = await chooseFrom(c, 'عمليات لم تكتمل', [
      for (final p in rows)
        (p, '${paymentKind(p.kind)} • ${moneyText(p.amount)} • ${p.providerName ?? '—'} • ${paymentDay(p.updatedAt)}'),
    ]);
    if (p != null && c.mounted && shell.here(c)) shell.notice(c, paymentFailure(p.failureCode));
    return true;
  }
}
