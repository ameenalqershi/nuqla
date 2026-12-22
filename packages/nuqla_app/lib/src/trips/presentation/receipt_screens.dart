import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/slot_text.dart';
import '../trip_text.dart';
import '../viewed_trip.dart';

/// The receipt of a finished trip on the original rider 56.
final class ReceiptScreens extends ScreenFeature {
  const ReceiptScreens(this.viewed);

  final ViewedTrip viewed;
  static const _close = 'rider-56-fig-32:2662';

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('receipt-')) return null;
    final receipt = viewed.receipt;
    if (receipt == null) return slotText(original, key == 'receipt-title' ? 'الإيصال غير متاح' : '—');
    return slotText(original, switch (key) {
      'receipt-title' => 'فاتورة الرحلة ${tripReference(receipt.receiptNumber)}',
      'receipt-fare' => moneyText(receipt.fare),
      'receipt-wait' => moneyText(receipt.waitingFee),
      'receipt-tip' => moneyText(receipt.tip),
      'receipt-discount' => moneyText(receipt.discount),
      'receipt-paid' => moneyText(receipt.paid),
      _ => '—',
    });
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => screen.number != 56
      ? shown
      : [
          for (final a in shown)
            if (a.id == _close) a,
        ];

  @override
  bool? activate(BuildContext context, int screen, ScreenAction action) =>
      viewed.booking == null || screen != 56 ? null : action.id != _close;
}
