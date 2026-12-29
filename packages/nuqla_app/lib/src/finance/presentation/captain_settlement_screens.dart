import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../settlement_desk.dart';
import '../settlement_text.dart';
import 'open_settlement.dart';
import 'settlement_channels.dart';

/// The captain's weekly cash commission, on the original 9, 14 and 32.
final class CaptainSettlementScreens extends ScreenFeature {
  CaptainSettlementScreens(this.shell, this.desk);

  final ScreenShell shell;
  final SettlementDesk desk;
  int _offset = 0;

  static const _rows = {'captain-14-fig-19:2170': 0, 'captain-14-fig-19:2172': 1};
  Settlement? _row(int index) => _offset + index < desk.rows.length ? desk.rows[_offset + index] : null;
  Iterable<Settlement> get _unpaid => desk.rows.where((s) => s.status != 'paid');
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 14 ? desk.loadAll() : null;

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 14) return;
    _offset = 0;
    _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (await desk.loadAll() || !c.mounted || !shell.here(c)) return;
    if (desk.error case final error?) shell.notice(c, error);
  }

  @override
  Widget? value(String key, Text original) => key.startsWith('settle-') ? fittedLine(original, _text(key)) : null;

  String _text(String key) {
    if (key.startsWith('settle-row-'))
      return _rowText(int.parse(key.split('-').last), key.startsWith('settle-row-title'));
    final s = desk.selected;
    String one(String Function(Settlement) read) => s == null ? _waiting : read(s);
    return switch (key) {
      'settle-due' =>
        !desk.loaded
            ? _waiting
            : _unpaid.isEmpty
            ? 'لا عمولات مطلوبة'
            : settlementBalance(_unpaid, own: true),
      'settle-title' => s == null ? 'التسوية' : 'التسوية ${settlementNumber(s)}',
      'settle-period' => one(settlementPeriod),
      'settle-gross' => one((x) => moneyText(x.gross)),
      'settle-commission' => one(
        (x) => settlementDue(x).minorUnits == x.commission.minorUnits
            ? moneyText(x.commission)
            : '${moneyText(x.commission)} • ${owedToCaptain(x) ? 'لك' : 'عليك'} ${moneyText(absoluteMoney(settlementDue(x)))} بعد الخصومات',
      ),
      'settle-cash' => one((x) => moneyText(x.cashCollected)),
      'settle-net' => one((x) => moneyText(x.net)),
      'settle-state' => one(
        (x) => switch (x.status) {
          'paid' =>
            '${owedToCaptain(x) ? 'استلمت مستحقك' : 'سُددت العمولة'} ${x.paidAt == null ? '' : settlementDay(x.paidAt!)}',
          'approved' => owedToCaptain(x) ? 'لك مبلغ مستحق • اضغط للتفاصيل' : 'بانتظار السداد • اضغط لطرق السداد',
          _ => settlementState(x),
        },
      ),
      _ => '—',
    };
  }

  String _rowText(int slot, bool title) {
    final row = _row(slot);
    if (row == null) {
      if (slot > 0) return '';
      return title
          ? desk.busy
                ? 'جارٍ التحميل'
                : desk.loaded
                ? 'لا توجد تسويات بعد'
                : 'التسويات غير متاحة'
          : desk.loaded
          ? 'تصدر تسوية كل أسبوع فيه رحلات نقدية'
          : '';
    }
    return title ? 'تسوية ${settlementNumber(row)}' : '${settlementState(row)} • ${settlementOwed(row, own: true)}';
  }

  /// Each card is announced with the settlement it shows, and an empty one is not a button.
  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> original) => switch (screen.number) {
    32 when desk.selected?.status == 'approved' => [
      ...original,
      const ScreenAction('settle-pay', 'طرق سداد العمولة', Rect.fromLTWH(20, 500, 350, 65), 32),
    ],
    14 => [
      for (final a in original)
        if (_rows[a.id] case final index?) ...[
          if (_row(index) case final row?)
            ScreenAction(a.id, 'تسوية ${settlementNumber(row)}', a.rect, a.target, visible: a.visible),
        ] else
          a,
    ],
    _ => original,
  };

  /// Two settlements at a time, newest first.
  @override
  bool hasBelow(int screen) => screen == 14 && _offset + 2 < desk.rows.length;

  @override
  bool swipe(BuildContext c, int screen, double velocity) {
    if (screen != 14) return false;
    if (velocity.abs() < 100) return true;
    final to = _offset + (velocity < 0 ? 2 : -2);
    if (to >= 0 && to < desk.rows.length) {
      _offset = to;
      desk.notify();
    }
    return true;
  }

  @override
  Set<int>? get pressScreens => const {9, 14, 32};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (t == null) return null;
    if (screen == 9 && t == 14) return false;
    if (screen == 32 && t == 48) return false;
    if (action.id == 'settle-pay') {
      if (desk.selected case final s? when !desk.busy) await showSettlementChannels(shell, c, s);
      return true;
    }
    if (!(screen == 9 || screen == 14) || t != 32) return null;
    if (_rows[action.id] case final index?) {
      final row = _row(index);
      return row == null ? true : openSettlement(shell, desk, c, row);
    }
    // The commission statement is the oldest settlement still to pay, otherwise the latest one.
    if (screen == 9 && !desk.busy && !await desk.loadAll()) {
      if (c.mounted && shell.here(c)) shell.notice(c, desk.error ?? 'التسويات غير متاحة');
      return true;
    }
    if (!c.mounted || !shell.here(c) || desk.busy) return true;
    if (desk.rows.isEmpty) {
      shell.notice(c, 'لا توجد عمولات مستحقة بعد');
      return true;
    }
    return openSettlement(shell, desk, c, _unpaid.isEmpty ? desk.rows.first : _unpaid.last);
  }
}
