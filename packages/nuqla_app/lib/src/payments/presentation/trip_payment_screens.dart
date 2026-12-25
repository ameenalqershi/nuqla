import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/money_text.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../trips/viewed_trip.dart';
import '../money_desk.dart';
import 'payment_journey.dart';

/// Paying a finished trip without cash, on the original rider 9 and 22.
final class TripPaymentScreens extends ScreenFeature {
  TripPaymentScreens(this.shell, this.desk, this.journey);

  final ScreenShell shell;
  final RiderMoney desk;
  final PaymentJourney journey;
  ViewedTrip get trip => journey.trip;

  /// The row marked on screen 22 while a finished trip is being paid.
  String? _method;

  static const _cash = 'rider-22-local-2-None-20-115',
      _wallet = 'rider-22-local-3-None-20-191',
      _provider = 'rider-22-local-4-None-20-267',
      _confirm = 'rider-22-local-4-None-20-754';

  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  @override
  void enter(BuildContext c, int screen) {
    if (screen == 7) {
      desk.trip = null;
      _method = null;
    } else if (screen == 22) {
      _method = 'cash';
      _load(c);
    }
  }

  Future<void> _load(BuildContext c) async {
    if (!await desk.load() && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
  }

  @override
  Widget? value(String key, Text original) => switch (key) {
    'cash-payment-description' when desk.trip != null => fittedText(original, 'الدفع للكابتن${_mark('cash')}'),
    'cash-payment-wallet' => fittedText(original, _walletText),
    'cash-payment-provider' => fittedText(
      original,
      desk.open.isEmpty ? _waiting : 'اختر مزود الدفع${_mark('provider')}',
    ),
    _ => null,
  };

  String get _walletText => desk.wallet == null || desk.balance == null
      ? _waiting
      : '${moneyText(desk.balance!)}${desk.sandbox ? ' • تجريبي' : ''}${_mark('wallet')}';

  String _mark(String method) => desk.trip != null && _method == method ? ' • محددة' : '';

  @override
  Set<int>? get pressScreens => const {7, 9, 22};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    if (screen == 22) return _payWith(c, a);
    if (screen == 7) return a.target == 22 ? false : null;
    final due = a.target == 56 ? trip.unpaid() : null;
    if (due == null) return null;
    desk.trip = due;
    shell.go(c, 22);
    return true;
  }

  /// Booking stays in cash. A finished trip can be paid from here until the captain confirms cash.
  Future<bool?> _payWith(BuildContext c, ScreenAction a) async {
    final paying = desk.trip != null;
    if (a.id == _wallet || a.id == _provider) {
      final method = a.id == _wallet ? 'wallet' : 'provider';
      if (method == 'wallet' ? desk.wallet == null : desk.open.isEmpty) {
        shell.notice(c, desk.busy ? 'جارٍ التحميل' : 'هذه الطريقة غير متاحة');
        return true;
      }
      if (!paying) {
        shell.notice(c, 'تُحجز الرحلة نقدًا، ويمكنك دفعها إلكترونيًا بعد انتهائها من «الفاتورة»');
        return true;
      }
      _method = method;
      desk.tell();
      return false;
    }
    if (!paying) return null;
    if (a.id == _cash) {
      _method = 'cash';
      desk.tell();
      return false;
    }
    if (a.id != _confirm) {
      desk.trip = null;
      return false;
    }
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    switch (_method) {
      case 'wallet':
        final due = desk.trip!.due;
        if (desk.balance != null && desk.balance!.minorUnits < due.minorUnits) {
          shell.notice(c, 'رصيد المحفظة لا يكفي لدفع ${moneyText(due)}');
          return true;
        }
        final answer = await confirmChange(
          c,
          'دفع أجرة الرحلة',
          ['المبلغ ${moneyText(due)} من محفظة نقلة${desk.sandbox ? ' (تجريبي)' : ''}'],
          const [('pay', 'دفع')],
        );
        if (answer == null || !c.mounted) return true;
        return journey.start(c, await desk.pay(desk.wallet!.id));
      case 'provider':
        shell.go(c, 23);
        return true;
      default:
        desk.trip = null;
        shell.notice(c, 'ادفع للكابتن نقدًا. تصدر الفاتورة بعد تأكيده الاستلام');
        Navigator.of(c).pop();
        return true;
    }
  }
}
