import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../finance/cash_earnings_controller.dart';
import '../shared/change_confirmation.dart';
import '../staff/staff_sheets.dart' show chooseFrom;
import 'money_desk.dart';

/// What the payment screens need from the running app.
final class PaymentHost {
  const PaymentHost({required this.role, required this.notice, required this.go, required this.here, required this.money, required this.field,
    required this.input, required this.phone, this.unpaid, this.paid, this.tripPaid, this.interval = const Duration(seconds: 3)});
  final String role;
  final void Function(BuildContext, String) notice;
  final void Function(BuildContext, int) go;
  final bool Function(BuildContext) here;
  final String Function(Money) money;
  final TextEditingController Function(String) field;
  final Widget Function(String key, Text original, {int? length, TextInputType? keyboard, String? hint, bool enabled}) input;
  final String? Function(String typed) phone;
  /// The finished trip on screen 9 while its fare is still owed.
  final UnpaidTrip? Function()? unpaid;
  /// The electronically paid trip whose invoice is open and that has no tip yet.
  final UnpaidTrip? Function()? paid;
  /// Reads the trip and its invoice again after money moved.
  final Future<void> Function()? tripPaid;
  final Duration interval;
}

const tipShares = [0, 500, 1000, 2000, 3000];
const _months = ['يناير', 'فبراير', 'مارس', 'أبريل', 'مايو', 'يونيو', 'يوليو', 'أغسطس', 'سبتمبر', 'أكتوبر', 'نوفمبر', 'ديسمبر'];
String paymentDay(DateTime at) { final d = CashEarningsController.yemenTime(at); return '${d.day} ${_months[d.month - 1]} • ${'${d.hour}'.padLeft(2, '0')}:${'${d.minute}'.padLeft(2, '0')}'; }
String paymentState(String status) => switch (status) { 'succeeded' => 'ناجحة', 'pending' => 'قيد المعالجة', 'refunded' => 'مستردة', 'failed' => 'لم تكتمل', _ => 'غير معروفة' };
String paymentFailure(String? code) => switch (code) {
  'insufficient_funds' => 'الرصيد في محفظتك الإلكترونية لا يكفي. لم يُخصم شيء.',
  'expired' => 'لم يرد مزود الدفع في الوقت المحدد. لم يُضف أي مبلغ.',
  _ => 'لم يؤكد مزود الدفع العملية. جرّب مرة أخرى أو اختر وسيلة أخرى.',
};
String withdrawalState(String status) => switch (status) {
  'pending' => 'قيد المراجعة', 'processing' => 'قيد التحويل', 'succeeded' => 'ناجحة', 'rejected' => 'مرفوضة', 'failed' => 'لم تكتمل', _ => 'غير معروفة',
};
String withdrawalReason(String? code) => switch (code) {
  'wrong_account' || 'account_rejected' => 'رقم المحفظة غير صحيح أو لا يستقبل التحويل. راجع البيانات ثم أعد الطلب.',
  'needs_review' => 'يحتاج الطلب إلى مراجعة. تواصل مع الدعم.',
  'suspicious' => 'أُوقف الطلب للمراجعة. تواصل مع الدعم.',
  _ => 'تعذر إكمال التحويل. راجع البيانات ثم أعد الطلب.',
};

/// Sample values were short and Latin; real ones are Arabic and may be longer, so they shrink inside the same box.
Widget paymentText(Text original, String shown) {
  final lines = (original.data?.length ?? 0) > 45;
  final text = Text(shown, style: original.style, textAlign: original.textAlign, textHeightBehavior: original.textHeightBehavior,
      textDirection: shown.contains(RegExp('[؀-ۿ]')) ? TextDirection.rtl : original.textDirection, maxLines: lines ? 3 : 1);
  if (lines) return text;
  return FittedBox(fit: BoxFit.scaleDown, alignment: switch (original.textAlign) {
    TextAlign.center => Alignment.center, TextAlign.left => Alignment.centerLeft, _ => Alignment.centerRight }, child: text);
}

/// Money on the original rider 17, 18, 22, 23, 25, 43 to 45, 53, 55, 56 and 60.
final class RiderPaymentScreens {
  RiderPaymentScreens(this.desk, this.host);
  final RiderMoney desk;
  final PaymentHost host;
  /// The row marked on screen 22 while a finished trip is being paid.
  String? _method;
  int? _tip;

  static const _gates = ['rider-23-local-2-None-20-130', 'rider-23-local-3-None-20-206', 'rider-23-local-4-None-20-282', 'rider-23-local-5-None-20-358',
    'rider-23-local-6-None-20-434', 'rider-23-local-7-None-20-510', 'rider-23-local-8-None-20-586'];
  static const _tips = ['rider-25-local-2-None-20-115', 'rider-25-local-3-None-20-191', 'rider-25-local-4-None-20-267', 'rider-25-local-5-None-20-343', 'rider-25-local-6-None-20-419'];
  static const _cash = 'rider-22-local-2-None-20-115', _wallet = 'rider-22-local-3-None-20-191', _provider = 'rider-22-local-4-None-20-267', _confirm = 'rider-22-local-4-None-20-754';

  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  void enter(BuildContext c, int screen) {
    if (screen != 45) desk.unwatch();
    Future<void> show(Future<bool> work) async {
      if (!await work && c.mounted && host.here(c) && desk.error != null) host.notice(c, desk.error!);
    }
    switch (screen) {
      case 7: desk.trip = null; _method = null;
      case 17:
        desk.trip = null; desk.quote = null; host.field('epay-top-amount').clear(); show(desk.load());
      case 22: _method = 'cash'; show(desk.load());
      case 25: _tip = null; show(desk.loadPreferences());
      case 45: desk.watch(host.interval, () { if (c.mounted && host.here(c)) _finish(c); });
      case 53:
        for (final key in const ['epay-send-phone', 'epay-send-amount', 'epay-send-note']) { host.field(key).clear(); }
        desk.transfer = null;
      case 60: show(desk.loadReceipt());
    }
  }

  Widget value(String key, Text original) => switch (key) {
    'epay-top-amount' || 'epay-send-amount' => host.input(key, original, length: 9, keyboard: TextInputType.number, hint: 'بالريال', enabled: !desk.busy),
    'epay-send-phone' => host.input(key, original, length: 16, keyboard: TextInputType.phone, hint: '+9677XXXXXXXX', enabled: !desk.busy),
    'epay-send-note' => host.input(key, original, length: 200, hint: 'اختياري', enabled: !desk.busy),
    _ => paymentText(original, text(key)),
  };

  String text(String key) {
    final p = desk.payment, q = desk.quote, t = desk.transfer, r = desk.receipt, slot = int.tryParse(key.split('-').last);
    String pay(Money? Function() read) { final m = read(); return m == null ? _waiting : host.money(m); }
    if (key.startsWith('epay-gate-')) {
      final gate = slot! < desk.providers.length ? desk.providers[slot] : null;
      if (gate == null) return slot == 0 && key.startsWith('epay-gate-name') ? desk.busy ? 'جارٍ التحميل' : 'لا توجد وسائل دفع متاحة' : '';
      return key.startsWith('epay-gate-name') ? gate.name : !gate.enabled ? 'متوقفة مؤقتًا' : gate.id == desk.provider?.id ? 'محددة' : 'محفظة إلكترونية';
    }
    if (key.startsWith('epay-tip-note-')) {
      final share = tipShares[slot!], now = _tip ?? desk.preferences?.autoTipBasisPoints ?? (desk.preferences == null ? -1 : 0);
      return share == now ? 'محددة' : share == 0 ? 'لا يُخصم شيء' : 'من قيمة الرحلة';
    }
    return switch (key) {
      'epay-top-method' => desk.provider?.name ?? _waiting,
      'epay-review-amount' => pay(() => q?.amount), 'epay-review-fee' => pay(() => q?.fee), 'epay-review-total' => pay(() => q?.total),
      'cash-payment-wallet' => desk.wallet == null || desk.balance == null ? _waiting : '${host.money(desk.balance!)}${desk.sandbox ? ' • تجريبي' : ''}${_mark('wallet')}',
      'cash-payment-provider' => desk.open.isEmpty ? _waiting : 'اختر مزود الدفع${_mark('provider')}',
      'epay-result-reference' => p == null ? '—' : 'المرجع: ${p.reference}',
      'epay-failed-note' => paymentFailure(p?.failureCode),
      'epay-done-note' => p?.kind == 'fare' ? 'دُفعت أجرة رحلتك. تجد التفاصيل في الفاتورة.' : 'تم تحديث رصيد محفظتك. راجع العملية في السجل.',
      'epay-done-amount' => p == null ? '—' : host.money(p.amount),
      'epay-send-recipient' => t == null ? _waiting : '${t.recipientDisplayName} • \u2066${t.maskedRecipient}\u2069',
      'epay-send-total' => pay(() => t?.amount), 'epay-send-fee' => pay(() => t?.fee),
      'epay-slip-reference' => r?.reference ?? _waiting, 'epay-slip-amount' => pay(() => r?.total),
      'epay-slip-state' => r == null ? _waiting : paymentState(r.status), 'epay-slip-provider' => r == null ? _waiting : r.providerName ?? '—',
      'epay-slip-date' => r == null ? _waiting : paymentDay(r.occurredAt),
      _ => '—',
    };
  }
  String _mark(String method) => desk.trip != null && _method == method ? ' • محددة' : '';

  /// Only rows with a real value behind them are buttons, announced with that value.
  List<ScreenAction> actions(int screen, List<ScreenAction> original) => switch (screen) {
    17 => [...original, const ScreenAction('epay-top-method', 'طريقة الدفع', Rect.fromLTWH(20, 216, 350, 75), 17)],
    23 => [for (final a in original) if (_gates.indexOf(a.id) case final i) if (i < 0) a else if (i < desk.providers.length)
      // The registered area starts 15 below the original card, and the selection frame is drawn on it.
      ScreenAction(a.id, desk.providers[i].name, a.rect.shift(const Offset(0, -15)), a.target, visible: a.visible, selection: a.selection)],
    56 => [...original, if (host.paid?.call() != null) const ScreenAction('epay-tip', 'إضافة إكرامية', Rect.fromLTWH(20, 272, 350, 68), 56)],
    _ => original,
  };

  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    final t = a.target;
    void say(String text) => host.notice(c, text);
    bool gone() => !c.mounted || !host.here(c);
    Future<bool> failed(String text) async { if (!gone()) say(desk.error ?? text); return true; }
    if (screen == 7 && const [17, 22, 53, 25].contains(t)) return false;
    if (screen == 7 && t == 39) return null;
    if (screen == 9 && t == 56) {
      final due = host.unpaid?.call();
      if (due == null) return null;
      desk.trip = due; host.go(c, 22); return true;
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
          if (p != null) { desk.provider = p; desk.tell(); }
          return true;
        }
        final amount = readRials(host.field('epay-top-amount').text);
        if (amount == null) { say('اكتب المبلغ بالريال دون كسور'); return true; }
        if (!await desk.ask(amount)) return failed('تعذر حساب المبلغ');
        return gone();
      case 18: return desk.quote == null;
      case 23:
        final row = _gates.indexOf(a.id);
        if (row >= 0) {
          if (row >= desk.providers.length) return true;
          if (!desk.providers[row].enabled) { say('هذه الوسيلة متوقفة مؤقتًا'); return true; }
          desk.provider = desk.providers[row]; desk.tell();
          return false;
        }
        return _charge(c);
      case 25:
        final row = _tips.indexOf(a.id);
        if (row >= 0) { if (desk.preferences != null) { _tip = tipShares[row]; desk.tell(); } return false; }
        if (!await desk.saveTip(_tip ?? desk.preferences?.autoTipBasisPoints ?? 0)) return failed('تعذر حفظ الإكرامية');
        if (gone()) return true;
        say(_tip == 0 ? 'أُوقفت الإكرامية التلقائية' : 'تُضاف الإكرامية عند دفع الرحلة إلكترونيًا');
        Navigator.of(c).pop(); return true;
      case 43:
        if (desk.payment?.kind == 'fare') { if (desk.trip == null) { _home(c); return true; } host.go(c, 22); return true; }
        host.go(c, 17); return true;
      case 44:
        if (t == 60) return desk.payment == null;
        _home(c); return true;
      case 45:
        if (t == 7) { _home(c); return true; }
        if (!await desk.refresh()) return failed('تعذر التحقق من العملية');
        if (gone()) return true;
        if (desk.payment?.status == 'pending') { say('ما زالت العملية قيد المعالجة'); } else { _finish(c); }
        return true;
      case 53:
        final phone = host.phone(host.field('epay-send-phone').text), amount = readRials(host.field('epay-send-amount').text), note = host.field('epay-send-note').text.trim();
        if (phone == null) { say('اكتب رقم هاتف يمني صحيحًا'); return true; }
        if (amount == null) { say('اكتب المبلغ بالريال دون كسور'); return true; }
        if (!await desk.askTransfer(phone, amount, note.isEmpty ? null : note)) return failed('تعذر مراجعة التحويل');
        return gone();
      case 55:
        if (desk.transfer == null) return true;
        if (!await desk.send()) return failed('تعذر التحويل');
        if (gone()) return true;
        say('تم التحويل'); _home(c); return true;
      case 60: _home(c); return true;
    }
    return null;
  }

  void _home(BuildContext c) {
    desk.unwatch();
    final navigator = Navigator.of(c);
    final trip = desk.payment?.kind == 'fare';
    navigator.popUntil((r) => r.isFirst || r.settings.name == (trip ? '/screen/9' : '/screen/7'));
    // After a fare the trip stays underneath, so going back from the wallet returns to it.
    if (trip) { navigator.pushNamed('/screen/7'); } else { navigator.pushReplacementNamed('/screen/7'); }
  }

  void _finish(BuildContext c) {
    final done = desk.payment?.status == 'succeeded';
    if (done && desk.payment?.kind == 'fare') host.tripPaid?.call();
    Navigator.of(c).pushReplacementNamed('/screen/${done ? 44 : 43}');
  }

  Future<bool> _charge(BuildContext c) async {
    void say(String text) { if (c.mounted && host.here(c)) host.notice(c, text); }
    final gate = desk.provider;
    if (gate == null) { say('اختر وسيلة الدفع'); return true; }
    if (desk.trip != null) return _start(c, await desk.pay(gate.id));
    final reviewed = desk.quote;
    if (reviewed == null) return true;
    // The fee belongs to the gateway, so another one is priced again before anything is charged.
    if (desk.quotedProvider != gate.id) {
      if (!await desk.ask(reviewed.amount)) { desk.quote = null; say(desk.error ?? 'تعذر حساب المبلغ'); return true; }
      if (!c.mounted || !host.here(c)) return true;
      if (desk.quote!.total.minorUnits != reviewed.total.minorUnits) { say('تغيرت رسوم العملية. راجعها قبل الدفع'); Navigator.of(c).pop(); return true; }
    }
    return _start(c, await desk.topUp());
  }

  Future<bool> _start(BuildContext c, bool sent) async {
    if (!c.mounted || !host.here(c)) return true;
    if (!sent) { host.notice(c, desk.error ?? 'تعذر بدء الدفع'); return true; }
    if (desk.payment?.status == 'pending') { Navigator.of(c).pushReplacementNamed('/screen/45'); } else { _finish(c); }
    return true;
  }

  /// Booking stays in cash. A finished trip can be paid from here until the captain confirms cash.
  Future<bool?> _payWith(BuildContext c, ScreenAction a) async {
    final paying = desk.trip != null;
    if (a.id == _wallet || a.id == _provider) {
      final method = a.id == _wallet ? 'wallet' : 'provider';
      if (method == 'wallet' ? desk.wallet == null : desk.open.isEmpty) { host.notice(c, desk.busy ? 'جارٍ التحميل' : 'هذه الطريقة غير متاحة'); return true; }
      if (!paying) { host.notice(c, 'تُحجز الرحلة نقدًا، ويمكنك دفعها إلكترونيًا بعد انتهائها من «الفاتورة»'); return true; }
      _method = method; desk.tell();
      return false;
    }
    if (!paying) return null;
    if (a.id == _cash) { _method = 'cash'; desk.tell(); return false; }
    if (a.id != _confirm) { desk.trip = null; return false; }
    if (desk.busy) return true;
    switch (_method) {
      case 'wallet':
        final due = desk.trip!.due;
        if (desk.balance != null && desk.balance!.minorUnits < due.minorUnits) { host.notice(c, 'رصيد المحفظة لا يكفي لدفع ${host.money(due)}'); return true; }
        final answer = await confirmChange(c, 'دفع أجرة الرحلة', ['المبلغ ${host.money(due)} من محفظة نقلة${desk.sandbox ? ' (تجريبي)' : ''}'], const [('pay', 'دفع')]);
        if (answer == null || !c.mounted) return true;
        return _start(c, await desk.pay(desk.wallet!.id));
      case 'provider': host.go(c, 23); return true;
      default:
        desk.trip = null;
        host.notice(c, 'ادفع للكابتن نقدًا. تصدر الفاتورة بعد تأكيده الاستلام');
        Navigator.of(c).pop(); return true;
    }
  }

  Future<bool> _tipNow(BuildContext c) async {
    final trip = host.paid?.call();
    if (trip == null || desk.busy) return true;
    final share = await chooseFrom(c, 'إكرامية للكابتن من محفظتك', [for (final s in tipShares.skip(1))
      if (_share(trip.due, s) case final m when m.minorUnits > 0) (m, '${s ~/ 100}% • ${host.money(m)}')]);
    if (share == null || !c.mounted || !host.here(c)) return true;
    if (!await desk.tip(trip.id, share)) { if (c.mounted && host.here(c)) host.notice(c, desk.error ?? 'تعذر إرسال الإكرامية'); return true; }
    await host.tripPaid?.call();
    if (c.mounted && host.here(c)) host.notice(c, 'وصلت إكراميتك إلى الكابتن. شكرًا لك');
    return true;
  }
  static Money _share(Money fare, int basisPoints) => Money(minorUnits: fare.minorUnits * basisPoints ~/ 10000 ~/ 100 * 100, currency: 'YER');
}

/// Withdrawals on the original captain 26, 39, 40, 41 and 51.
final class CaptainPaymentScreens {
  CaptainPaymentScreens(this.desk, this.host);
  final CaptainMoney desk;
  final PaymentHost host;
  int _offset = 0;
  static const _rows = ['captain-51-fig-32:2768', 'captain-51-fig-32:2770', 'captain-51-fig-32:2772'];
  Withdrawal? _row(int i) => _offset + i < desk.rows.length ? desk.rows[_offset + i] : null;

  void enter(BuildContext c, int screen) {
    Future<void> show(Future<bool> work) async {
      if (!await work && c.mounted && host.here(c) && desk.error != null) host.notice(c, desk.error!);
    }
    if (screen == 26) { host.field('epay-out-amount').clear(); host.field('epay-out-phone').clear(); show(desk.load()); }
    if (screen == 51) { _offset = 0; show(desk.list()); }
  }

  Widget value(String key, Text original) => switch (key) {
    'epay-out-amount' => host.input(key, original, length: 9, keyboard: TextInputType.number, enabled: !desk.busy,
        hint: desk.balance == null ? 'بالريال' : 'حتى ${host.money(desk.balance!)}'),
    'epay-out-phone' when desk.account == null => host.input(key, original, length: 16, keyboard: TextInputType.phone, hint: '+9677XXXXXXXX', enabled: !desk.busy),
    _ => paymentText(original, text(key)),
  };

  String text(String key) {
    final w = desk.selected, slot = int.tryParse(key.split('-').last);
    if (key.startsWith('epay-out-title-') || key.startsWith('epay-out-state-')) {
      final row = _row(slot!), title = key.startsWith('epay-out-title-');
      if (row == null) return slot > 0 ? '' : title ? desk.busy ? 'جارٍ التحميل' : desk.loaded ? 'لا توجد طلبات سحب' : 'الطلبات غير متاحة' : '';
      return title ? '\u2066#${row.referenceNumber}\u2069' : '${withdrawalState(row.status)} • ${host.money(row.amount)}';
    }
    return switch (key) {
      'epay-out-wallet' => desk.account?.label ?? desk.provider?.name ?? (desk.busy ? 'جارٍ التحميل' : 'غير متاح'),
      'epay-out-phone' => desk.account?.maskedAccount ?? '—',
      'epay-out-sum' => w == null ? '—' : '${host.money(w.amount)} • ${withdrawalState(w.status)}',
      'epay-out-reason' => withdrawalReason(w?.reasonCode),
      _ => '—',
    };
  }

  List<ScreenAction> actions(int screen, List<ScreenAction> original) => switch (screen) {
    26 => [...original, const ScreenAction('epay-out-wallet', 'المحفظة', Rect.fromLTWH(20, 216, 350, 75), 26)],
    51 => [for (final a in original) if (_rows.indexOf(a.id) case final i) if (i < 0) a else if (_row(i) case final row?)
      ScreenAction(a.id, '${row.referenceNumber} • ${withdrawalState(row.status)}', a.rect, a.target, visible: a.visible)],
    _ => original,
  };

  /// Three requests at a time, newest first.
  bool swipe(int screen, double velocity) {
    if (screen != 51) return false;
    if (velocity.abs() < 100 || desk.busy) return true;
    final to = _offset + (velocity < 0 ? 3 : -3);
    if (to >= 0 && to < desk.rows.length) { _offset = to; desk.tell(); }
    else if (velocity < 0 && desk.next != null) { desk.list(more: true).then((ok) { if (ok && to < desk.rows.length) { _offset = to; desk.tell(); } }); }
    return true;
  }

  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    final t = a.target;
    if (screen == 9 && (t == 26 || t == 51)) return false;
    if (!const [26, 39, 40, 41, 51].contains(screen)) return null;
    if (t == null) return desk.busy && screen == 26;
    if (t == 9) { Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/9'); return true; }
    if (screen == 41 && t == 17) return null;
    if (desk.busy) return true;
    if (screen == 51 && _rows.contains(a.id)) {
      final row = _row(_rows.indexOf(a.id));
      if (row == null) return true;
      final done = await desk.open(row);
      if (!c.mounted || !host.here(c)) return true;
      if (!done) { host.notice(c, desk.error ?? 'تعذر فتح الطلب'); return true; }
      host.go(c, switch (desk.selected!.status) { 'succeeded' => 40, 'rejected' || 'failed' => 41, _ => 39 });
      return true;
    }
    if (screen != 26) return false;
    if (a.id == 'epay-out-wallet') {
      final to = await chooseFrom<Object>(c, 'حوّل إلى', [
        for (final s in desk.accounts) (s, '${s.label} • \u2066${s.maskedAccount}\u2069'),
        for (final p in desk.providers) (p, desk.accounts.isEmpty ? p.name : 'رقم جديد • ${p.name}'),
        if (desk.account != null) ('edit', 'تعديل رقم ${desk.account!.label}')]);
      if (to == 'edit' && c.mounted) {
        final typed = await askForValue(c, 'رقم المحفظة الجديد', '', length: 13), phone = typed == null ? null : host.phone(typed);
        if (typed == null || !c.mounted || !host.here(c)) return true;
        if (phone == null) { host.notice(c, 'اكتب رقم محفظة صحيحًا'); return true; }
        final done = await desk.rename(desk.account!, phone);
        if (c.mounted && host.here(c)) host.notice(c, done ? 'عُدّل رقم المحفظة' : desk.error ?? 'تعذر تعديل الرقم');
      }
      if (to is PayoutMethod) desk.choose(saved: to);
      if (to is RiderPaymentProvider) desk.choose(other: to);
      return true;
    }
    final amount = readRials(host.field('epay-out-amount').text), phone = desk.account == null ? host.phone(host.field('epay-out-phone').text) : null;
    if (amount == null) { host.notice(c, 'اكتب المبلغ بالريال دون كسور'); return true; }
    if (desk.balance != null && amount.minorUnits > desk.balance!.minorUnits) { host.notice(c, 'المتاح للسحب ${host.money(desk.balance!)}'); return true; }
    if (desk.account == null && phone == null) { host.notice(c, 'اكتب رقم محفظتك الإلكترونية'); return true; }
    final answer = await confirmChange(c, 'طلب سحب', ['المبلغ ${host.money(amount)}', 'إلى ${text('epay-out-wallet')} • \u2066${desk.account?.maskedAccount ?? phone}\u2069',
      'يُحجز المبلغ حتى تُراجع نقلة الطلب'], const [('send', 'إرسال الطلب')]);
    if (answer == null || !c.mounted) return true;
    final done = await desk.request(amount, phone);
    if (!c.mounted || !host.here(c)) return true;
    if (!done) { host.notice(c, desk.error ?? 'تعذر إرسال الطلب'); return true; }
    Navigator.of(c).pushReplacementNamed('/screen/39');
    return true;
  }
}
