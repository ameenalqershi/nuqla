import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../wallet_read_controller.dart';

/// The balance on the original rider 7 and captain 9, and its movements on
/// rider 24 and captain 48.
final class WalletScreens extends ScreenFeature {
  WalletScreens(this.shell, this.wallet, {this.payable = false});

  final ScreenShell shell;
  final WalletReadController wallet;

  /// Whether the wallet can be charged and used to pay.
  final bool payable;

  bool get _rider => shell.role == 'rider';
  int get _balance => _rider ? 7 : 9;
  int get _history => _rider ? 24 : 48;

  @override
  Widget? value(String key, Text original) => key.startsWith('wallet-') ? slotText(original, _text(key)) : null;

  String _text(String key) {
    final controller = wallet;
    if (!controller.canRead) {
      return key == 'wallet-available' ? 'غير متاح' : '';
    }
    if (key == 'wallet-available') {
      final balance = controller.wallet;
      return balance != null
          ? moneyText(balance.available)
          : controller.busy
          ? 'جارٍ التحميل'
          : 'غير متاح';
    }
    if (key == 'wallet-status') {
      if (controller.busy) return 'جارٍ التحميل';
      if (controller.wallet == null) return 'تعذر جلب الرصيد';
      return '${controller.wallet!.mode == 'sandbox' ? 'تجريبي • ' : ''}محجوز: ${moneyText(controller.wallet!.held)}';
    }
    final parts = key.split('-');
    final index = int.tryParse(parts.last);
    if (index == null || index < 0 || index >= 4) return '';
    if (index >= controller.entries.length) {
      if (index == 0 && parts[1] == 'label') {
        return controller.busy
            ? 'جارٍ التحميل'
            : controller.error != null
            ? 'تعذر جلب السجل'
            : 'لا توجد حركات';
      }
      return '';
    }
    final entry = controller.entries[index];
    if (parts[1] == 'amount') {
      return '${entry.direction == 'credit' ? '+' : '−'} ${moneyText(entry.amount)}';
    }
    return switch (entry.kind) {
      'funding' => 'شحن مؤكد',
      'transfer' => 'تحويل الرصيد',
      'hold' => 'حجز الرصيد',
      'release' => 'فك حجز الرصيد',
      'payment' => 'دفع رحلة',
      'earning' => 'أرباح رحلة',
      'refund' => 'استرداد',
      _ => '',
    };
  }

  /// Preview transaction cards must never open a sample receipt or trip.
  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => screen.number != _history
      ? shown
      : [
          for (final a in shown)
            if (a.target == null) a,
        ];

  @override
  void enter(BuildContext context, int screen) {
    if (screen == _balance || _rider && screen == 52) {
      unawaited(wallet.loadWallet());
    } else if (screen == _history) {
      unawaited(wallet.loadHistory());
    } else {
      wallet.reset();
    }
  }

  /// Another screen may have read or changed the money meanwhile.
  @override
  void resume(BuildContext context, int screen) {
    if (screen == _balance || screen == _history || _rider && screen == 52) enter(context, screen);
  }

  @override
  bool? activate(BuildContext c, int screen, ScreenAction action) {
    if (screen == _balance) {
      final history = _rider ? 'rider-07-fig-19:2016' : 'captain-09-fig-32:2706';
      if (action.id == history && wallet.canRead) return false;
      // The balance opens the page about the wallet, which invites to charge it.
      if (_rider && payable && action.target == 39) return false;
      if (action.target == null) {
        wallet.reset();
        return false;
      }
      shell.notice(c, 'هذه العملية المالية غير متاحة بعد');
      return true;
    }
    if (screen == _history) {
      if (action.target != null) return true;
      return false;
    }
    if (_rider && screen == 39 && action.target == _balance) {
      Navigator.of(c).pop();
      return true;
    }
    return _rider && screen == 31 && action.id == 'rider-31-fig-19:1992' ||
            !_rider && screen == 8 && action.id == 'captain-08-local-2-9-190-677'
        ? false
        : null;
  }

  @override
  bool hasBelow(int screen) => screen == _history && wallet.hasNext;

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    if (screen != _history) return false;
    if (velocity.abs() >= 100 && ModalRoute.of(c)?.isCurrent == true) {
      await (velocity < 0 ? wallet.nextPage() : wallet.previousPage());
    }
    return true;
  }
}
