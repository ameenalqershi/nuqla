import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/copy_text.dart';
import '../../shared/money_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../trip_text.dart';
import '../viewed_trip.dart';

/// The receipt of a finished trip on the original rider 56.
final class ReceiptScreens extends ScreenFeature {
  const ReceiptScreens(this.shell, this.viewed, {this.openLink});

  final ScreenShell shell;
  final ViewedTrip viewed;
  final Future<bool> Function(Uri link)? openLink;
  static const _close = 'rider-56-fig-32:2662', _share = 'rider-56-local-1-None-20-754';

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
            if (a.id == _close || a.id == _share && viewed.receipt != null) a,
        ];

  @override
  Set<int>? get pressScreens => const {56};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (action.id == _share && viewed.receipt != null) {
      await _send(c);
      return true;
    }
    return viewed.booking == null ? null : action.id != _close;
  }

  /// The invoice as a message, with the same amounts as the screen.
  String get _message {
    final trip = viewed.trip, receipt = viewed.receipt!;
    return [
      'فاتورة رحلة نُقلة ${tripReference(receipt.receiptNumber)}',
      if (trip != null) ...['من ${trip.pickup.label} إلى ${trip.destination.label}', tripDateText(trip.bookedAt)],
      'أجرة الرحلة: ${moneyText(receipt.fare)}',
      if (receipt.waitingFee.minorUnits > 0) 'الانتظار: ${moneyText(receipt.waitingFee)}',
      if (receipt.tip.minorUnits > 0) 'الإكرامية: ${moneyText(receipt.tip)}',
      if (receipt.discount.minorUnits > 0) 'الخصم: ${moneyText(receipt.discount)}',
      'الإجمالي المدفوع: ${moneyText(receipt.paid)}',
    ].join('\n');
  }

  Future<void> _send(BuildContext c) async {
    final way = await chooseFrom(c, 'مشاركة الفاتورة', [
      if (openLink != null) ('whatsapp', 'واتساب'),
      ('copy', 'نسخ الفاتورة'),
    ]);
    if (way == null || !c.mounted || !shell.here(c)) return;
    final text = _message;
    if (way == 'whatsapp' && await openLink!(Uri.parse('https://wa.me/?text=${Uri.encodeComponent(text)}'))) return;
    final copied = await copyText(text);
    if (!c.mounted || !shell.here(c)) return;
    shell.notice(
      c,
      !copied
          ? 'تعذر نسخ الفاتورة'
          : way == 'copy'
          ? 'نُسخت الفاتورة. الصقها حيث تريد'
          : 'تعذر فتح واتساب، فنسخنا الفاتورة لتلصقها بنفسك',
    );
  }
}
