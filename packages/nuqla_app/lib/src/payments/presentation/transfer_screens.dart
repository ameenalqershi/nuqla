import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/phone_number.dart';
import '../../shared/money_text.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../money_desk.dart';
import 'payment_journey.dart';

/// Sending money to another rider, on the original rider 53 and 55.
final class TransferScreens extends ScreenFeature {
  TransferScreens(this.shell, this.desk, this.journey);

  final ScreenShell shell;
  final RiderMoney desk;
  final PaymentJourney journey;
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 53) return;
    for (final key in const ['epay-send-phone', 'epay-send-amount', 'epay-send-note']) {
      shell.field(key).clear();
    }
    desk.transfer = null;
  }

  @override
  Widget? value(String key, Text original) => !key.startsWith('epay-send-')
      ? null
      : switch (key) {
          'epay-send-amount' => shell.input(
            key,
            original,
            length: 9,
            keyboard: TextInputType.number,
            hint: 'بالريال',
            next: 'epay-send-note',
            enabled: !desk.busy,
          ),
          'epay-send-phone' => shell.input(
            key,
            original,
            length: 16,
            keyboard: TextInputType.phone,
            hint: '+9677XXXXXXXX',
            next: 'epay-send-amount',
            enabled: !desk.busy,
          ),
          'epay-send-note' => shell.input(key, original, length: 200, hint: 'اختياري', enabled: !desk.busy),
          _ => fittedText(original, _text(key)),
        };

  String _text(String key) {
    final t = desk.transfer;
    if (t == null) return _waiting;
    return switch (key) {
      'epay-send-recipient' => '${t.recipientDisplayName} • \u2066${t.maskedRecipient}\u2069',
      'epay-send-total' => moneyText(t.amount),
      'epay-send-fee' => moneyText(t.fee),
      _ => '—',
    };
  }

  @override
  Set<int>? get pressScreens => const {7, 53, 55};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    if (screen == 7) return a.target == 53 ? false : null;
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    if (a.target == null) return false;
    return screen == 53 ? _review(c) : _send(c);
  }

  Future<bool> _review(BuildContext c) async {
    void say(String text) => shell.notice(c, text);
    bool gone() => !c.mounted || !shell.here(c);
    Future<bool> failed(String text) async {
      if (!gone()) say(desk.error ?? text);
      return true;
    }

    final phone = yemenPhone(shell.field('epay-send-phone').text),
        amount = readRials(shell.field('epay-send-amount').text),
        note = shell.field('epay-send-note').text.trim();
    if (phone == null) {
      say('اكتب رقم هاتف يمني صحيحًا');
      return true;
    }
    if (amount == null) {
      say(rialsProblem(shell.field('epay-send-amount').text));
      return true;
    }
    if (!await desk.askTransfer(phone, amount, note.isEmpty ? null : note)) return failed('تعذر مراجعة التحويل');
    return gone();
  }

  Future<bool> _send(BuildContext c) async {
    void say(String text) => shell.notice(c, text);
    bool gone() => !c.mounted || !shell.here(c);
    Future<bool> failed(String text) async {
      if (!gone()) say(desk.error ?? text);
      return true;
    }

    if (desk.transfer == null) return true;
    if (!await desk.send()) return failed('تعذر التحويل');
    if (gone()) return true;
    say('تم التحويل');
    journey.home(c);
    return true;
  }
}
