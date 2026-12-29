import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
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
import 'reconciliation_screens.dart';

/// Asking for a refund and deciding on one, on the original control 17, 34 and 56.
final class RefundScreens extends ScreenFeature {
  RefundScreens(this.shell, this.desk, this.reviews, this.matching);

  final ScreenShell shell;
  final PaymentOperations desk;
  final PaymentReviewScreens reviews;
  final ReconciliationScreens matching;
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 17 && desk.canRefund ? desk.loadRefunds() : null;

  @override
  void enter(BuildContext c, int screen) {
    if (screen == 17 && desk.canRefund) _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (!await desk.loadRefunds() && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
  }

  @override
  Widget? value(String key, Text original) =>
      key.startsWith('epay-back-') || key == 'epay-wait-reference' ? fittedText(original, _text(key)) : null;

  String _text(String key) {
    final r = desk.refund, slot = int.tryParse(key.split('-').last);
    if (key.startsWith('epay-back-title-') || key.startsWith('epay-back-note-')) {
      final row = desk.waiting.skip(slot!).firstOrNull, title = key.startsWith('epay-back-title-');
      if (row == null)
        return slot > 0
            ? ''
            : title
            ? desk.refunds == null
                  ? _waiting
                  : 'لا توجد طلبات معلقة'
            : desk.refunds == null
            ? ''
            : 'اضغط «السجل» لطلب جديد';
      return title
          ? isolated('#${row.referenceNumber}')
          : '${moneyText(row.amount)} • ${refundReasons[row.reasonCode] ?? row.reasonCode}';
    }
    return switch (key) {
      'epay-back-trip' =>
        desk.payment != null
            ? '${isolated(desk.payment!.reference)} • ${paymentKind(desk.payment!.kind)}'
            : r != null
            ? isolated('#${r.referenceNumber}')
            : 'اختر العملية',
      'epay-back-amount' => switch (r?.amount ?? desk.amount) {
        final x? => moneyText(x),
        _ => '—',
      },
      'epay-back-reason' => refundReasons[r?.reasonCode ?? desk.reason] ?? 'اختر السبب',
      'epay-back-method' => refundWays[r?.refundMethod ?? desk.method] ?? '—',
      'epay-wait-reference' => r == null ? '—' : '#${r.referenceNumber}',
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> original) => switch (screen.number) {
    17 => [
      for (final a in original)
        if (_refundRow(a.id) case final i)
          if (i < 0)
            a
          else if (desk.waiting.skip(i).firstOrNull case final row?)
            ScreenAction(a.id, row.referenceNumber, a.rect, a.target, visible: a.visible),
    ],
    34 when desk.payment != null => [
      ...original,
      const ScreenAction('epay-back-amount', 'المبلغ', Rect.fromLTWH(20, 216, 350, 75), 34),
      const ScreenAction('epay-back-reason', 'السبب', Rect.fromLTWH(20, 307, 350, 75), 34),
      const ScreenAction('epay-back-method', 'طريقة الاسترداد', Rect.fromLTWH(20, 398, 350, 75), 34),
    ],
    _ => original,
  };
  static int _refundRow(String id) => const ['control-17-fig-19:2304', 'control-17-fig-19:2306'].indexOf(id);

  @override
  Set<int>? get pressScreens => const {17, 34, 56};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    if (a.target == null) return null;
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    return switch (screen) {
      17 => _openRefund(c, a),
      34 => _editRequest(c, a.id),
      _ => _leaveWaiting(c, a.target!),
    };
  }

  Future<bool> _openRefund(BuildContext c, ScreenAction a) async {
    final row = _refundRow(a.id);
    if (row < 0) return _history(c);
    final r = desk.waiting.skip(row).firstOrNull;
    if (r == null) return true;
    desk.refund = r;
    desk.payment = null;
    desk.tell();
    return false;
  }

  Future<bool> _editRequest(BuildContext c, String button) async {
    bool say(String text) {
      if (c.mounted && shell.here(c)) shell.notice(c, text);
      return true;
    }

    if (button == 'epay-back-amount') {
      final typed = await askForValue(
        c,
        'المبلغ بالريال (حتى ${moneyText(desk.left!)})',
        '${desk.amount!.minorUnits ~/ 100}',
      );
      if (typed == null || !c.mounted || !shell.here(c)) return true;
      final value = readRials(typed);
      if (value == null || value.minorUnits > desk.left!.minorUnits)
        return say('اكتب مبلغًا لا يتجاوز ${moneyText(desk.left!)}');
      desk.edit(amount: value);
      return true;
    }
    if (button == 'epay-back-reason') {
      desk.edit(
        reason: await chooseFrom(c, 'سبب الاسترداد', [for (final e in refundReasons.entries) (e.key, e.value)]),
      );
      return true;
    }
    if (button == 'epay-back-method') {
      desk.edit(
        method: await chooseFrom(c, 'أين يعود المبلغ؟', [for (final e in refundWays.entries) (e.key, e.value)]),
      );
      return true;
    }
    return _refund(c);
  }

  /// The provider answers later, so this screen only leads elsewhere.
  Future<bool> _leaveWaiting(BuildContext c, int to) async {
    if (to == 28) {
      shell.backTo(c, 28);
      return true;
    }
    if (desk.canMatch) return matching.choose(c, null);
    shell.denied(c, 'هذا الإجراء خارج صلاحياتك');
    return true;
  }

  Future<bool> _refund(BuildContext c) async {
    bool say(String text) {
      if (c.mounted && shell.here(c)) shell.notice(c, text);
      return true;
    }

    final r = desk.refund;
    if (r == null) {
      if (desk.payment == null) return true;
      if (desk.reason == null) return say('اختر سبب الاسترداد');
      if (!desk.may('pay-02.createRefund')) return shell.denied(c, 'هذا الإجراء خارج صلاحياتك');
      reviews.prepare((
        title: 'طلب استرداد',
        reference: isolated(desk.payment!.reference),
        amount: moneyText(desk.amount!),
        reason: '${refundReasons[desk.reason]} • يعتمده موظف آخر',
        back: 17,
        run: desk.createRefund,
        done: 'أُرسل الطلب. يعتمده موظف آخر',
      ));
      return false;
    }
    if (r.status != 'pending') return say('${refundState(r.status)}. لا إجراء متبقٍ');
    if (r.requesterId == desk.me) return say('أنت من طلب هذا الاسترداد. يلزم قرار موظف آخر');
    if (!desk.may('pay-02.decideRefund')) return shell.denied(c, 'هذا الإجراء خارج صلاحياتك');
    final answer = await choosePaymentDecision(c, 'قرار الاسترداد', 'اعتماد الاسترداد', refundRejections);
    if (answer == null || !c.mounted || !shell.here(c)) return true;
    final no = answer.isEmpty ? null : answer;
    reviews.prepare((
      title: no == null ? 'اعتماد استرداد' : 'رفض استرداد',
      reference: isolated('#${r.referenceNumber}'),
      amount: moneyText(r.amount),
      reason: no == null
          ? '${refundReasons[r.reasonCode]} • إلى ${refundWays[r.refundMethod] ?? 'العميل'}'
          : refundRejections[no]!,
      back: 17,
      run: () => desk.decideRefund(no),
      done: no == null ? 'اعتُمد الاسترداد' : 'رُفض الاسترداد',
    ));
    return false;
  }

  /// A new request, or what became of an earlier one.
  Future<bool> _history(BuildContext c) async {
    final row = await chooseFrom<Object>(c, 'سجل الاستردادات', [
      if (desk.may('pay-02.createRefund') && desk.may('pay-02.listPayments')) ('new', 'طلب استرداد جديد'),
      for (final r in desk.refunds ?? const <Refund>[])
        if (r.status != 'pending')
          (r, '${isolated('#${r.referenceNumber}')} • ${moneyText(r.amount)} • ${refundState(r.status)}'),
    ]);
    if (row == null || !c.mounted || !shell.here(c)) return true;
    if (row is Refund) {
      desk.refund = row;
      desk.payment = null;
      desk.tell();
      shell.go(c, 34);
      return true;
    }
    final done = await desk.loadPayments();
    if (!c.mounted || !shell.here(c)) return true;
    // A wallet top-up is the rider's own balance, so only money paid for a trip is refunded.
    final paid = desk.payments.where((p) => p.status == 'succeeded' && (p.kind == 'fare' || p.kind == 'tip')).toList();
    if (!done || paid.isEmpty) {
      shell.notice(c, done ? 'لا توجد دفعات إلكترونية قابلة للاسترداد' : desk.error ?? 'العمليات غير متاحة');
      return true;
    }
    final p = await chooseFrom(c, 'اختر العملية', [
      for (final p in paid)
        (p, '${paymentKind(p.kind)} • ${moneyText(p.amount)} • ${isolated(p.reference)} • ${paymentDay(p.updatedAt)}'),
    ]);
    if (p == null || !c.mounted || !shell.here(c)) return true;
    desk.begin(p);
    shell.go(c, 34);
    return true;
  }
}
