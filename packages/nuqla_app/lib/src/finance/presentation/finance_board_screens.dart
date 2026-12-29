import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shell/fitted_text.dart';
import '../../shell/report_chart_day.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../settlement_desk.dart';

/// The money of the whole service, on the original control 28 and the totals of 15.
final class FinanceBoardScreens extends ScreenFeature {
  FinanceBoardScreens(this.shell, this.desk);

  final ScreenShell shell;
  final SettlementDesk desk;
  String get _waiting => desk.boardBusy ? 'جارٍ التحميل' : 'غير متاح';

  static bool _owns(String key) =>
      key.startsWith('settle-board-') || key.startsWith('settle-day-') || key.startsWith('settle-withdrawals');

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 28 || screen == 15 ? desk.loadBoard() : null;

  @override
  void enter(BuildContext c, int screen) {
    if (screen == 28 || screen == 15) _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (await desk.loadBoard() || !c.mounted || !shell.here(c)) return;
    if (desk.boardError case final error?) shell.notice(c, error);
  }

  @override
  Widget? value(String key, Text original) {
    if (!_owns(key)) return null;
    if (key.startsWith('settle-day-')) {
      final days = [
        for (final d in desk.board?.daily ?? const <DailyEarnings>[]) (DateTime.parse(d.day), d.amount.minorUnits),
      ];
      return ReportChartDay(
        index: int.parse(key.split('-').last),
        days: days,
        label: original,
        describe: (amount) => moneyText(Money(minorUnits: amount, currency: 'YER')),
      );
    }
    return fittedLine(original, _text(key));
  }

  String _text(String key) {
    final b = desk.board;
    String all(String Function(FinancialDashboard) read) => b == null ? _waiting : read(b);
    String percent(int basisPoints) => '${(basisPoints / 100).round()}%';
    return switch (key) {
      'settle-board-revenue' => all((x) => moneyText(x.revenue)),
      'settle-board-commission' => all((x) => 'صافي العمولة ${moneyText(x.commission)}'),
      'settle-board-cash' => all((x) => moneyText(x.cash)),
      'settle-board-cash-share' => b == null ? '' : percent(b.cashBasisPoints),
      'settle-board-electronic' => all((x) => moneyText(x.electronic)),
      'settle-board-electronic-share' => b == null ? '' : percent(b.electronicBasisPoints),
      'settle-board-chart' => b == null ? 'الأداء — $_waiting' : 'إيراد آخر 7 أيام',
      'settle-board-open' => all((x) => moneyText(x.pendingSettlement)),
      'settle-board-paid' => all((x) => moneyText(x.paidSettlement)),
      'settle-board-mismatch' => all(
        (x) =>
            x.reconciliationMismatchCount == 0 ? 'لا توجد فروقات' : '${x.reconciliationMismatchCount} فروقات للمراجعة',
      ),
      'settle-withdrawals' => 'طلبات السحب',
      'settle-withdrawals-state' => 'تبدأ مع الدفع الإلكتروني',
      _ => '—',
    };
  }

  @override
  Set<int>? get pressScreens => const {1, 15, 26, 28};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    bool say(String text) {
      shell.notice(c, text);
      return true;
    }

    switch ((screen, action.target)) {
      case (1 || 26, 28):
        return desk.canReadBoard ? false : say('ليست لديك صلاحية عرض المالية');
      case (28, 15):
        return false;
      case (28, 16):
        return say('لا يوجد مزود دفع إلكتروني متعاقد معه بعد. كل المدفوعات الحالية نقدية.');
      case (15, 43):
        final wrong = desk.board?.reconciliationMismatchCount;
        return say(
          wrong == null
              ? _waiting
              : wrong == 0
              ? 'كل المبالغ المسجلة متطابقة'
              : 'رحلات مسجلة نقدًا ولها دفعة إلكترونية: $wrong. راجعها قبل اعتماد التسوية.',
        );
      default:
        return null;
    }
  }
}
