import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/money_text.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../money_desk.dart';
import 'payment_journey.dart';

/// Filling the wallet and choosing who takes the money, on the original rider 17, 18 and 23.
final class TopUpScreens extends ScreenFeature {
  TopUpScreens(this.shell, this.desk, this.journey);

  final ScreenShell shell;
  final RiderMoney desk;
  final PaymentJourney journey;
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  static const _gates = [
    'rider-23-local-2-None-20-130',
    'rider-23-local-3-None-20-206',
    'rider-23-local-4-None-20-282',
    'rider-23-local-5-None-20-358',
    'rider-23-local-6-None-20-434',
    'rider-23-local-7-None-20-510',
    'rider-23-local-8-None-20-586',
  ];

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 17 ? desk.load() : null;

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 17) return;
    desk.trip = null;
    desk.quote = null;
    shell.field('epay-top-amount').clear();
    _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (!await desk.load() && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
  }

  static bool _owns(String key) =>
      key.startsWith('epay-top-') || key.startsWith('epay-gate-') || key.startsWith('epay-review-');

  @override
  Widget? value(String key, Text original) => !_owns(key)
      ? null
      : key == 'epay-top-amount'
      ? shell.input(key, original, length: 9, keyboard: TextInputType.number, hint: 'بالريال', enabled: !desk.busy)
      : fittedText(original, _text(key));

  String _text(String key) {
    final q = desk.quote;
    String pay(Money? Function() read) {
      final m = read();
      return m == null ? _waiting : moneyText(m);
    }

    if (key.startsWith('epay-gate-')) {
      final slot = int.parse(key.split('-').last);
      final gate = slot < desk.providers.length ? desk.providers[slot] : null;
      if (gate == null)
        return slot == 0 && key.startsWith('epay-gate-name')
            ? desk.busy
                  ? 'جارٍ التحميل'
                  : 'لا توجد وسائل دفع متاحة'
            : '';
      return key.startsWith('epay-gate-name')
          ? gate.name
          : !gate.enabled
          ? 'متوقفة مؤقتًا'
          : gate.id == desk.provider?.id
          ? 'محددة'
          : 'محفظة إلكترونية';
    }
    return switch (key) {
      'epay-top-method' => desk.provider?.name ?? _waiting,
      'epay-review-amount' => pay(() => q?.amount),
      'epay-review-fee' => pay(() => q?.fee),
      'epay-review-total' => pay(() => q?.total),
      _ => '—',
    };
  }

  /// Only rows with a real value behind them are buttons, announced with that value.
  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> original) => switch (screen.number) {
    17 => [...original, const ScreenAction('epay-top-method', 'طريقة الدفع', Rect.fromLTWH(20, 216, 350, 75), 17)],
    23 => [
      for (final a in original)
        if (_gates.indexOf(a.id) case final i)
          if (i < 0)
            a
          else if (i < desk.providers.length)
            // The registered area starts 15 below the original card, and the selection frame is drawn on it.
            ScreenAction(
              a.id,
              desk.providers[i].name,
              a.rect.shift(const Offset(0, -15)),
              a.target,
              visible: a.visible,
              selection: a.selection,
            ),
    ],
    _ => original,
  };

  @override
  Set<int>? get pressScreens => const {7, 17, 18, 23};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    if (screen == 7) return a.target == 17 ? false : null;
    if (a.target == null && !_gates.contains(a.id)) return desk.busy;
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    return switch (screen) {
      17 => _ask(c, a.id),
      18 => desk.quote == null,
      _ => _chooseGate(c, a.id),
    };
  }

  Future<bool> _ask(BuildContext c, String button) async {
    void say(String text) => shell.notice(c, text);
    bool gone() => !c.mounted || !shell.here(c);
    Future<bool> failed(String text) async {
      if (!gone()) say(desk.error ?? text);
      return true;
    }

    if (button == 'epay-top-method') {
      final p = await chooseFrom(c, 'ادفع من', [for (final p in desk.open) (p, p.name)]);
      if (p != null) {
        desk.provider = p;
        desk.tell();
      }
      return true;
    }
    final amount = readRials(shell.field('epay-top-amount').text);
    if (amount == null) {
      say(rialsProblem(shell.field('epay-top-amount').text));
      return true;
    }
    if (!await desk.ask(amount)) return failed('تعذر حساب المبلغ');
    return gone();
  }

  Future<bool> _chooseGate(BuildContext c, String button) async {
    final row = _gates.indexOf(button);
    if (row >= 0) {
      if (row >= desk.providers.length) return true;
      if (!desk.providers[row].enabled) {
        shell.notice(c, 'هذه الوسيلة متوقفة مؤقتًا');
        return true;
      }
      desk.provider = desk.providers[row];
      desk.tell();
      return false;
    }
    return _charge(c);
  }

  Future<bool> _charge(BuildContext c) async {
    void say(String text) {
      if (c.mounted && shell.here(c)) shell.notice(c, text);
    }

    final gate = desk.provider;
    if (gate == null) {
      say('اختر وسيلة الدفع');
      return true;
    }
    if (desk.trip != null) return journey.start(c, await desk.pay(gate.id));
    final reviewed = desk.quote;
    if (reviewed == null) return true;
    // The fee belongs to the gateway, so another one is priced again before anything is charged.
    if (desk.quotedProvider != gate.id) {
      if (!await desk.ask(reviewed.amount)) {
        desk.quote = null;
        say(desk.error ?? 'تعذر حساب المبلغ');
        return true;
      }
      if (!c.mounted || !shell.here(c)) return true;
      if (desk.quote!.total.minorUnits != reviewed.total.minorUnits) {
        say('تغيرت رسوم العملية. راجعها قبل الدفع');
        Navigator.of(c).pop();
        return true;
      }
    }
    return journey.start(c, await desk.topUp());
  }
}
