import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../rider_cash_booking_controller.dart';

/// Choosing cash for a new trip on the original rider 22.
final class CashMethodScreens extends ScreenFeature {
  CashMethodScreens(this.shell, this.booking);

  final ScreenShell shell;
  final RiderCashBookingController? booking;

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('cash-payment-')) return null;
    final cash = booking?.cash;
    return slotText(original, switch (key) {
      'cash-payment-name' => cash?.label ?? 'النقد غير متاح',
      'cash-payment-description' => cash == null ? 'تعذر التحقق من طريقة الدفع' : 'الدفع للكابتن • محددة',
      _ => 'غير متاح',
    });
  }

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 22) unawaited(booking?.loadCash());
  }

  @override
  bool? activate(BuildContext c, int screen, ScreenAction action) {
    final booking = this.booking;
    if (booking == null || screen != 22) return null;
    switch (action.id) {
      case 'rider-22-fig-19:2463':
        return false;
      case 'rider-22-local-2-None-20-115':
        if (booking.cash == null) shell.notice(c, 'الدفع النقدي غير متاح');
      case 'rider-22-local-4-None-20-754' when booking.confirmCash():
        Navigator.of(c).pop();
      case 'rider-22-local-4-None-20-754':
        shell.notice(c, 'تعذر التحقق من طريقة الدفع');
      default:
        shell.notice(c, 'هذه الطريقة غير متاحة');
    }
    return true;
  }
}
