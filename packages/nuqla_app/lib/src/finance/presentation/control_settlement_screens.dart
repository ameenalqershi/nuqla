import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/money_text.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../settlement_desk.dart';
import '../settlement_text.dart';
import 'open_settlement.dart';

/// Approving and recording the weekly settlements, on the original control 15, 33, 48 and 70.
final class ControlSettlementScreens extends ScreenFeature {
  ControlSettlementScreens(this.shell, this.desk, {required this.captain});

  final ScreenShell shell;
  final SettlementDesk desk;

  /// The captain open on control 7.
  final Captain? Function() captain;

  /// What control 48 will do when confirmed.
  (String title, String reason, Future<bool> Function() run, String done, String? note)? _review;
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 70 ? desk.loadAll(captainId: captain()?.id, status: 'unpaid') : null;

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 48) _review = null;
    if (screen == 70) _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (await desk.loadAll(captainId: captain()?.id, status: 'unpaid') || !c.mounted || !shell.here(c)) return;
    if (desk.error case final error?) shell.notice(c, error);
  }

  @override
  Widget? value(String key, Text original) {
    if (!(key.startsWith('settle-') || key.startsWith('control-confirm-') && _review != null)) return null;
    return fittedLine(original, _text(key), alignment: key == 'settle-submit' ? Alignment.center : null);
  }

  String _text(String key) {
    final s = desk.selected;
    String one(String Function(Settlement) read) => s == null ? _waiting : read(s);
    String statement(Money Function(Settlement) of) => desk.loaded ? moneyText(settlementSum(desk.rows, of)) : _waiting;
    return switch (key) {
      'settle-captain' => one((x) => x.captainName ?? 'كابتن دون اسم مسجل'),
      'settle-amount' => one((x) => settlementOwed(x, own: false)),
      'settle-method' => one(
        (x) => settlementMethods.where((m) => m.$1 == x.collectionMethod).firstOrNull?.$2 ?? 'تُسجَّل عند السداد',
      ),
      'settle-reference' => one((x) => x.externalReference ?? settlementNumber(x)),
      'settle-submit' =>
        desk.busy
            ? 'جارٍ التنفيذ'
            : switch (desk.step) {
                SettlementStep.request => 'طلب الاعتماد',
                SettlementStep.waiting => 'بانتظار موظف آخر',
                SettlementStep.decide => 'مراجعة الاعتماد',
                SettlementStep.collect => s != null && owedToCaptain(s) ? 'تسجيل الدفع للكابتن' : 'تسجيل السداد',
                SettlementStep.done => 'تم السداد',
                SettlementStep.none => 'لا إجراء متاح لك',
              },
      'settle-statement-gross' => statement((x) => x.gross),
      'settle-statement-commission' => statement((x) => x.commission),
      'settle-statement-cash' => statement((x) => x.cashCollected),
      'settle-statement-due' => desk.loaded ? settlementBalance(desk.rows, own: false) : _waiting,
      'control-confirm-operation' => desk.busy ? 'جارٍ التنفيذ' : _review?.$1 ?? '—',
      'control-confirm-reference' => one((x) => '${settlementNumber(x)} • ${x.captainName ?? 'كابتن'}'),
      'control-confirm-amount-label' => 'المبلغ',
      'control-confirm-amount' => one((x) => settlementOwed(x, own: false)),
      'control-confirm-reason' => _review?.$2 ?? '—',
      _ => '—',
    };
  }

  @override
  Set<int>? get pressScreens => const {7, 15, 33, 48, 70};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (action.target == null) return null;
    bool denied(String text) {
      shell.notice(c, text);
      return true;
    }

    switch ((screen, action.target)) {
      case (7, 70):
        if (captain() == null) return true;
        return desk.canList ? false : denied('ليست لديك صلاحية عرض التسويات');
      case (15, 33):
        if (action.id == 'control-15-fig-19:2292')
          return denied('يبدأ سحب الأرباح مع تفعيل الدفع الإلكتروني. الكابتن يحتفظ بالنقد الذي حصّله.');
        if (!desk.canList) return denied('ليست لديك صلاحية عرض التسويات');
        return _choose(c, action.id == 'control-15-fig-19:2288' ? 'paid' : 'unpaid');
      case (70, 33):
        if (await shell.occupied(c, desk, () => desk.busy)) return true;
        if (desk.rows.isEmpty) return denied('لا توجد تسوية مطلوبة من هذا الكابتن');
        final row = desk.rows.length == 1
            ? desk.rows.single
            : await chooseFrom(c, 'اختر التسوية', [for (final s in desk.rows) (s, _line(s))]);
        return row == null || !c.mounted ? true : openSettlement(shell, desk, c, row);
      case (33, 48):
        return _start(c);
      case (48, _) when _review != null:
        return _confirm(c);
      default:
        return null;
    }
  }

  String _line(Settlement s) =>
      '${s.captainName ?? 'كابتن دون اسم'} • ${settlementPeriod(s)} • ${settlementOwed(s, own: false)} • ${settlementState(s)}';

  Future<bool> _choose(BuildContext c, String status) async {
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    var done = await desk.load(status);
    while (c.mounted && shell.here(c)) {
      if (!done) {
        shell.notice(c, desk.error ?? 'التسويات غير متاحة');
        return true;
      }
      if (desk.rows.isEmpty) {
        shell.notice(c, status == 'paid' ? 'لم تُسدد أي تسوية بعد' : 'لا توجد تسويات معلقة');
        return true;
      }
      final row = await chooseFrom<Object>(c, status == 'paid' ? 'تسويات منفذة' : 'تسويات معلقة', [
        for (final s in desk.rows) (s, _line(s)),
        if (desk.next != null) ('more', 'عرض المزيد'),
      ]);
      if (row == null || !c.mounted) return true;
      if (row is Settlement) return openSettlement(shell, desk, c, row);
      done = await desk.load(status, more: true);
    }
    return true;
  }

  /// The button of 33 depends on where the settlement stands. Nothing is sent before 48 is confirmed.
  Future<bool> _start(BuildContext c) async {
    final s = desk.selected;
    if (desk.busy || s == null) return true;
    switch (desk.step) {
      case SettlementStep.request:
        _review = (
          'طلب اعتماد تسوية',
          settlementSteps(s).isEmpty ? 'يعتمدها موظف آخر' : settlementSteps(s).join(' • '),
          desk.request,
          'أُرسل طلب الاعتماد',
          'ينتظر الآن قرار موظف آخر. سُجّل الطلب في سجل التدقيق.',
        );
      case SettlementStep.decide:
        final answer = await chooseFrom(c, 'قرار الاعتماد', const [(true, 'اعتماد التسوية'), (false, 'رفض الطلب')]);
        if (answer == null) return true;
        _review = (
          answer ? 'اعتماد تسوية' : 'رفض طلب الاعتماد',
          [settlementPeriod(s), ...settlementSteps(s)].join(' • '),
          () => desk.decide(approve: answer),
          answer ? 'تم اعتماد التسوية' : 'رُفض طلب الاعتماد',
          null,
        );
      case SettlementStep.collect:
        final method = await chooseFrom(
          c,
          owedToCaptain(s) ? 'كيف سُلّم المبلغ للكابتن؟' : 'كيف سدد الكابتن العمولة؟',
          settlementMethods,
        );
        if (method == null || !c.mounted || !shell.here(c)) return true;
        final reference = (await askForText(
          c,
          'رقم المرجع',
          switch (method) {
            'office' => 'رقم سند القبض',
            'wallet' => 'رقم عملية المحفظة',
            _ => 'رقم الحوالة',
          },
          action: 'متابعة',
          length: 60,
        ))?.trim();
        if (reference == null || !c.mounted || !shell.here(c)) return true;
        if (reference.length < 3) {
          shell.notice(c, 'اكتب رقم المرجع (3 أحرف على الأقل)');
          return true;
        }
        _review = (
          owedToCaptain(s) ? 'تسجيل الدفع للكابتن' : 'تسجيل سداد العمولة',
          '${settlementMethods.firstWhere((m) => m.$1 == method).$2} • $reference',
          () => desk.collect(method, reference),
          owedToCaptain(s) ? 'سُجّل الدفع للكابتن' : 'سُجّل سداد العمولة',
          null,
        );
      case SettlementStep.waiting:
        shell.notice(c, 'أنت من طلب الاعتماد أو لا تملك صلاحيته. يلزم قرار موظف آخر.');
        return true;
      case SettlementStep.done:
        shell.notice(c, 'سُجّل سداد هذه التسوية');
        return true;
      case SettlementStep.none:
        shell.notice(c, 'لا تملك صلاحية الإجراء التالي على هذه التسوية');
        return true;
    }
    if (!c.mounted || !shell.here(c) || !identical(desk.selected, s)) {
      _review = null;
      return true;
    }
    return false;
  }

  Future<bool> _confirm(BuildContext c) async {
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    final (_, _, send, title, note) = _review!;
    final done = await send();
    if (!c.mounted || !shell.here(c)) return true;
    if (!done) {
      shell.notice(c, desk.error ?? 'تعذر تنفيذ الإجراء');
      return true;
    }
    final navigator = Navigator.of(c);
    navigator.popUntil((r) => r.isFirst || r.settings.name == '/screen/15' || r.settings.name == '/screen/70');
    shell.done = (title: title, note: note);
    navigator.pushNamed('/screen/55');
    return true;
  }
}
