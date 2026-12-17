import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../money_desk.dart';
import '../../shared/money_text.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/fitted_text.dart';
import '../../trips/viewed_trip.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../payment_text.dart';
import '../../shared/phone_number.dart';

/// Money on the original rider 17, 18, 22, 23, 25, 43 to 45, 53, 55, 56 and 60.
final class RiderPaymentScreens extends ScreenFeature {
  RiderPaymentScreens(this.shell, this.desk, {required this.trip, required this.interval});

  final ScreenShell shell;
  final RiderMoney desk;

  /// The finished trip that is open: paid from here, or given a tip.
  final ViewedTrip trip;

  /// The pause between two questions about a payment in progress.
  final Duration interval;

  /// The row marked on screen 22 while a finished trip is being paid.
  String? _method;
  int? _tip;

  static const _gates = [
    'rider-23-local-2-None-20-130',
    'rider-23-local-3-None-20-206',
    'rider-23-local-4-None-20-282',
    'rider-23-local-5-None-20-358',
    'rider-23-local-6-None-20-434',
    'rider-23-local-7-None-20-510',
    'rider-23-local-8-None-20-586',
  ];
  static const _tips = [
    'rider-25-local-2-None-20-115',
    'rider-25-local-3-None-20-191',
    'rider-25-local-4-None-20-267',
    'rider-25-local-5-None-20-343',
    'rider-25-local-6-None-20-419',
  ];
  static const _cash = 'rider-22-local-2-None-20-115',
      _wallet = 'rider-22-local-3-None-20-191',
      _provider = 'rider-22-local-4-None-20-267',
      _confirm = 'rider-22-local-4-None-20-754';

  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 45) desk.unwatch();
    Future<void> show(Future<bool> work) async {
      if (!await work && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
    }

    switch (screen) {
      case 7:
        desk.trip = null;
        _method = null;
      case 17:
        desk.trip = null;
        desk.quote = null;
        shell.field('epay-top-amount').clear();
        show(desk.load());
      case 22:
        _method = 'cash';
        show(desk.load());
      case 25:
        _tip = null;
        show(desk.loadPreferences());
      case 45:
        desk.watch(interval, () {
          if (c.mounted && shell.here(c)) _finish(c);
        });
      case 53:
        for (final key in const ['epay-send-phone', 'epay-send-amount', 'epay-send-note']) {
          shell.field(key).clear();
        }
        desk.transfer = null;
      case 60:
        show(desk.loadReceipt());
    }
  }

  @override
  Widget? value(String key, Text original) =>
      !(key.startsWith('epay-') || key == 'cash-payment-wallet' || key == 'cash-payment-provider')
      ? null
      : switch (key) {
          'epay-top-amount' || 'epay-send-amount' => shell.input(
            key,
            original,
            length: 9,
            keyboard: TextInputType.number,
            hint: 'بالريال',
            enabled: !desk.busy,
          ),
          'epay-send-phone' => shell.input(
            key,
            original,
            length: 16,
            keyboard: TextInputType.phone,
            hint: '+9677XXXXXXXX',
            enabled: !desk.busy,
          ),
          'epay-send-note' => shell.input(key, original, length: 200, hint: 'اختياري', enabled: !desk.busy),
          _ => fittedText(original, text(key)),
        };

  String text(String key) {
    final p = desk.payment,
        q = desk.quote,
        t = desk.transfer,
        r = desk.receipt,
        slot = int.tryParse(key.split('-').last);
    String pay(Money? Function() read) {
      final m = read();
      return m == null ? _waiting : moneyText(m);
    }

    if (key.startsWith('epay-gate-')) {
      final gate = slot! < desk.providers.length ? desk.providers[slot] : null;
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
    if (key.startsWith('epay-tip-note-')) {
      final share = tipShares[slot!],
          now = _tip ?? desk.preferences?.autoTipBasisPoints ?? (desk.preferences == null ? -1 : 0);
      return share == now
          ? 'محددة'
          : share == 0
          ? 'لا يُخصم شيء'
          : 'من قيمة الرحلة';
    }
    return switch (key) {
      'epay-top-method' => desk.provider?.name ?? _waiting,
      'epay-review-amount' => pay(() => q?.amount),
      'epay-review-fee' => pay(() => q?.fee),
      'epay-review-total' => pay(() => q?.total),
      'cash-payment-wallet' =>
        desk.wallet == null || desk.balance == null
            ? _waiting
            : '${moneyText(desk.balance!)}${desk.sandbox ? ' • تجريبي' : ''}${_mark('wallet')}',
      'cash-payment-provider' => desk.open.isEmpty ? _waiting : 'اختر مزود الدفع${_mark('provider')}',
      'epay-result-reference' => p == null ? '—' : 'المرجع: ${p.reference}',
      'epay-failed-note' => paymentFailure(p?.failureCode),
      'epay-done-note' =>
        p?.kind == 'fare'
            ? 'دُفعت أجرة رحلتك. تجد التفاصيل في الفاتورة.'
            : 'تم تحديث رصيد محفظتك. راجع العملية في السجل.',
      'epay-done-amount' => p == null ? '—' : moneyText(p.amount),
      'epay-send-recipient' => t == null ? _waiting : '${t.recipientDisplayName} • \u2066${t.maskedRecipient}\u2069',
      'epay-send-total' => pay(() => t?.amount),
      'epay-send-fee' => pay(() => t?.fee),
      'epay-slip-reference' => r?.reference ?? _waiting,
      'epay-slip-amount' => pay(() => r?.total),
      'epay-slip-state' => r == null ? _waiting : paymentState(r.status),
      'epay-slip-provider' => r == null ? _waiting : r.providerName ?? '—',
      'epay-slip-date' => r == null ? _waiting : paymentDay(r.occurredAt),
      _ => '—',
    };
  }

  String _mark(String method) => desk.trip != null && _method == method ? ' • محددة' : '';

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
    56 => [
      ...original,
      if (trip.tippable() != null) const ScreenAction('epay-tip', 'إضافة إكرامية', Rect.fromLTWH(20, 272, 350, 68), 56),
    ],
    _ => original,
  };

  @override
  Set<int>? get pressScreens => const {7, 9, 17, 18, 22, 23, 25, 43, 44, 45, 53, 55, 56, 60};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    final t = a.target;
    void say(String text) => shell.notice(c, text);
    bool gone() => !c.mounted || !shell.here(c);
    Future<bool> failed(String text) async {
      if (!gone()) say(desk.error ?? text);
      return true;
    }

    if (screen == 7 && const [17, 22, 53, 25].contains(t)) return false;
    if (screen == 7 && t == 39) return null;
    if (screen == 9 && t == 56) {
      final due = trip.unpaid();
      if (due == null) return null;
      desk.trip = due;
      shell.go(c, 22);
      return true;
    }
    if (screen == 56 && a.id == 'epay-tip') return _tipNow(c);
    if (screen == 22) return _payWith(c, a);
    if (!const [17, 18, 23, 25, 43, 44, 45, 53, 55, 60].contains(screen)) return null;
    if (t == null && !_gates.contains(a.id) && !_tips.contains(a.id)) return desk.busy ? true : false;
    if (desk.busy) return true;
    switch (screen) {
      case 17:
        if (a.id == 'epay-top-method') {
          final p = await chooseFrom(c, 'ادفع من', [for (final p in desk.open) (p, p.name)]);
          if (p != null) {
            desk.provider = p;
            desk.tell();
          }
          return true;
        }
        final amount = readRials(shell.field('epay-top-amount').text);
        if (amount == null) {
          say('اكتب المبلغ بالريال دون كسور');
          return true;
        }
        if (!await desk.ask(amount)) return failed('تعذر حساب المبلغ');
        return gone();
      case 18:
        return desk.quote == null;
      case 23:
        final row = _gates.indexOf(a.id);
        if (row >= 0) {
          if (row >= desk.providers.length) return true;
          if (!desk.providers[row].enabled) {
            say('هذه الوسيلة متوقفة مؤقتًا');
            return true;
          }
          desk.provider = desk.providers[row];
          desk.tell();
          return false;
        }
        return _charge(c);
      case 25:
        final row = _tips.indexOf(a.id);
        if (row >= 0) {
          if (desk.preferences != null) {
            _tip = tipShares[row];
            desk.tell();
          }
          return false;
        }
        if (!await desk.saveTip(_tip ?? desk.preferences?.autoTipBasisPoints ?? 0)) return failed('تعذر حفظ الإكرامية');
        if (gone()) return true;
        say(_tip == 0 ? 'أُوقفت الإكرامية التلقائية' : 'تُضاف الإكرامية عند دفع الرحلة إلكترونيًا');
        Navigator.of(c).pop();
        return true;
      case 43:
        if (desk.payment?.kind == 'fare') {
          if (desk.trip == null) {
            _home(c);
            return true;
          }
          shell.go(c, 22);
          return true;
        }
        shell.go(c, 17);
        return true;
      case 44:
        if (t == 60) return desk.payment == null;
        _home(c);
        return true;
      case 45:
        if (t == 7) {
          _home(c);
          return true;
        }
        if (!await desk.refresh()) return failed('تعذر التحقق من العملية');
        if (gone()) return true;
        if (desk.payment?.status == 'pending') {
          say('ما زالت العملية قيد المعالجة');
        } else {
          _finish(c);
        }
        return true;
      case 53:
        final phone = yemenPhone(shell.field('epay-send-phone').text),
            amount = readRials(shell.field('epay-send-amount').text),
            note = shell.field('epay-send-note').text.trim();
        if (phone == null) {
          say('اكتب رقم هاتف يمني صحيحًا');
          return true;
        }
        if (amount == null) {
          say('اكتب المبلغ بالريال دون كسور');
          return true;
        }
        if (!await desk.askTransfer(phone, amount, note.isEmpty ? null : note)) return failed('تعذر مراجعة التحويل');
        return gone();
      case 55:
        if (desk.transfer == null) return true;
        if (!await desk.send()) return failed('تعذر التحويل');
        if (gone()) return true;
        say('تم التحويل');
        _home(c);
        return true;
      case 60:
        _home(c);
        return true;
    }
    return null;
  }

  void _home(BuildContext c) {
    desk.unwatch();
    final navigator = Navigator.of(c);
    final trip = desk.payment?.kind == 'fare';
    navigator.popUntil((r) => r.isFirst || r.settings.name == (trip ? '/screen/9' : '/screen/7'));
    // After a fare the trip stays underneath, so going back from the wallet returns to it.
    if (trip) {
      navigator.pushNamed('/screen/7');
    } else {
      navigator.pushReplacementNamed('/screen/7');
    }
  }

  void _finish(BuildContext c) {
    final done = desk.payment?.status == 'succeeded';
    if (done && desk.payment?.kind == 'fare') unawaited(trip.settled());
    Navigator.of(c).pushReplacementNamed('/screen/${done ? 44 : 43}');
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
    if (desk.trip != null) return _start(c, await desk.pay(gate.id));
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
    return _start(c, await desk.topUp());
  }

  Future<bool> _start(BuildContext c, bool sent) async {
    if (!c.mounted || !shell.here(c)) return true;
    if (!sent) {
      shell.notice(c, desk.error ?? 'تعذر بدء الدفع');
      return true;
    }
    if (desk.payment?.status == 'pending') {
      Navigator.of(c).pushReplacementNamed('/screen/45');
    } else {
      _finish(c);
    }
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
    if (desk.busy) return true;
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
        return _start(c, await desk.pay(desk.wallet!.id));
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

  Future<bool> _tipNow(BuildContext c) async {
    final finished = trip.tippable();
    if (finished == null || desk.busy) return true;
    final share = await chooseFrom(c, 'إكرامية للكابتن من محفظتك', [
      for (final s in tipShares.skip(1))
        if (_share(finished.due, s) case final m when m.minorUnits > 0) (m, '${s ~/ 100}% • ${moneyText(m)}'),
    ]);
    if (share == null || !c.mounted || !shell.here(c)) return true;
    if (!await desk.tip(finished.id, share)) {
      if (c.mounted && shell.here(c)) shell.notice(c, desk.error ?? 'تعذر إرسال الإكرامية');
      return true;
    }
    await trip.settled();
    if (c.mounted && shell.here(c)) shell.notice(c, 'وصلت إكراميتك إلى الكابتن. شكرًا لك');
    return true;
  }

  static Money _share(Money fare, int basisPoints) =>
      Money(minorUnits: fare.minorUnits * basisPoints ~/ 10000 ~/ 100 * 100, currency: 'YER');
}
