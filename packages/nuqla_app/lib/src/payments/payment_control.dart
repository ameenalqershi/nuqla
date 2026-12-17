import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../shared/change_confirmation.dart';
import '../staff/staff_sheets.dart' show chooseFrom;
import 'money_desk.dart';
import 'payment_screens.dart' show PaymentHost, paymentDay, paymentFailure, paymentText, withdrawalState;

const refundReasons = {'duplicate': 'عملية مكررة', 'trip_cancelled': 'رحلة ملغاة', 'wrong_amount': 'مبلغ غير صحيح', 'service': 'مشكلة في الخدمة'};
const refundRejections = {'not_justified': 'لا يوجد سبب كافٍ', 'wrong_amount': 'المبلغ غير صحيح', 'needs_review': 'يحتاج إلى مراجعة'};
const withdrawalRejections = {'wrong_account': 'بيانات المحفظة غير صحيحة', 'needs_review': 'يحتاج إلى مراجعة', 'suspicious': 'نشاط غير معتاد'};
const _ways = {'original': 'وسيلة الدفع الأصلية', 'wallet': 'محفظة نقلة'};
String refundState(String status) => switch (status) { 'pending' => 'بانتظار القرار', 'approved' => 'قيد التنفيذ', 'succeeded' => 'اكتمل', 'failed' => 'لم يكتمل', 'rejected' => 'مرفوض', _ => 'غير معروف' };
String _kind(String? kind) => switch (kind) { 'topUp' => 'شحن محفظة', 'fare' => 'أجرة رحلة', 'tip' => 'إكرامية', 'refund' => 'استرداد', _ => 'عملية' };
String _number(String text) => '\u2066$text\u2069';

/// Payments as staff see them: the day, refunds, withdrawals, matching and the gateways.
final class PaymentOperations extends MoneyDesk {
  PaymentOperations(super.auth, super.client);
  PaymentOperationsSummary? summary;
  List<Refund>? refunds;
  List<Withdrawal>? withdrawals;
  List<PaymentIntent> payments = const [];
  Refund? refund;
  /// A refund being prepared; nothing is sent before it is reviewed.
  PaymentIntent? payment;
  Money? amount;
  String? reason, method;
  Withdrawal? withdrawal;
  Reconciliation? match;
  PaymentProviderStatus? gate;

  bool get canRefund => may('pay-02.listRefunds');
  bool get canWithdraw => may('fin-01.listWithdrawals') && may('fin-01.getWithdrawal');
  bool get canMatch => may('fin-01.listReconciliations') && may('fin-01.getReconciliation');
  bool get canGate => may('pay-02.listPaymentProviders') && may('pay-02.getPaymentProvider');
  Iterable<Refund> get waiting => (refunds ?? const <Refund>[]).where((r) => r.status == 'pending');

  Future<bool> loadSummary() => run((api) async { final s = await api.getPaymentOperationsSummary(); return () => summary = s; });
  Future<bool> loadRefunds() => run((api) async {
    final all = await everyPage((c) async { final p = await api.listRefunds(cursor: c, limit: 100); return (p.items, p.nextCursor); });
    return () => refunds = List.unmodifiable(all);
  });
  Future<bool> loadWithdrawals() => run((api) async {
    final all = await everyPage((c) async { final p = await api.listWithdrawals(cursor: c, limit: 100); return (p.items, p.nextCursor); });
    return () => withdrawals = List.unmodifiable(all);
  });
  Future<bool> loadPayments() => run((api) async {
    final all = await everyPage((c) async { final p = await api.listPayments(cursor: c, limit: 100); return (p.items, p.nextCursor); }, pages: 3);
    return () => payments = List.unmodifiable(all);
  });
  Future<List<Reconciliation>?> matches() async {
    List<Reconciliation>? rows;
    await run((api) async {
      final all = await everyPage((c) async { final p = await api.listReconciliations(cursor: c, limit: 100); return (p.items, p.nextCursor); }, pages: 3);
      return () => rows = all;
    });
    return rows;
  }
  Future<List<PaymentProviderStatus>?> gates() async {
    List<PaymentProviderStatus>? rows;
    await run((api) async { final p = await api.listPaymentProviders(limit: 100); return () => rows = p.items; });
    return rows;
  }

  void begin(PaymentIntent p) { refund = null; payment = p; amount = _left(p); reason = null; method = 'original'; tell(); }
  static Money _left(PaymentIntent p) => Money(minorUnits: p.amount.minorUnits - (p.refunded?.minorUnits ?? 0), currency: p.amount.currency);
  Money? get left => payment == null ? null : _left(payment!);
  void edit({Money? amount, String? reason, String? method}) { this.amount = amount ?? this.amount; this.reason = reason ?? this.reason; this.method = method ?? this.method; tell(); }

  Future<bool> createRefund() {
    final p = payment!, sum = amount!, why = reason!, how = method!;
    return command('refund:${p.id}:${sum.minorUnits}:$why:$how', (api, key) => api.createRefund(
        body: RefundRequest(paymentId: p.id, amount: sum, reasonCode: why, refundMethod: how), idempotencyKey: key), (r) { refund = r; payment = null; });
  }
  Future<bool> decideRefund(String? rejection) {
    final r = refund!;
    return command('refund-decision:${r.id}:${r.version}:$rejection', (api, key) => api.decideRefund(id: r.id, ifMatch: '${r.version}', idempotencyKey: key,
        body: Decision(decision: rejection == null ? 'approve' : 'reject', reasonCode: rejection)), (x) => refund = x);
  }
  Future<bool> decideWithdrawal(String? rejection) {
    final w = withdrawal!;
    return command('withdrawal:${w.id}:${w.version}:$rejection', (api, key) => api.decideWithdrawal(id: w.id, ifMatch: '${w.version}', idempotencyKey: key,
        body: Decision(decision: rejection == null ? 'approve' : 'reject', reasonCode: rejection)), (x) => withdrawal = x);
  }
  Future<bool> approveMatch() {
    final m = match!;
    return command('match:${m.id}:${m.version}', (api, key) => api.decideReconciliation(id: m.id, ifMatch: '${m.version}', idempotencyKey: key,
        body: const Decision(decision: 'approve')), (x) => match = x);
  }
  Future<bool> switchGate() {
    final g = gate!;
    return command('gate:${g.id}:${g.version}:${!g.enabled}', (api, key) => api.updatePaymentProvider(id: g.id, ifMatch: '${g.version}', idempotencyKey: key,
        body: PaymentProviderUpdate(enabled: !g.enabled, mode: g.mode)), (x) => gate = x);
  }

  @override
  void forget() {
    summary = null; refunds = null; withdrawals = null; payments = const []; refund = null; payment = null; amount = null; reason = null; method = null;
    withdrawal = null; match = null; gate = null;
  }
}

/// The original control 15 (withdrawals), 16, 17, 34, 43, 48, 56 and 74.
final class PaymentControlScreens {
  PaymentControlScreens(this.desk, this.host);
  final PaymentOperations desk;
  final PaymentHost host;
  /// What control 48 will do when confirmed, and where it returns.
  ({String title, String reference, String amount, String reason, int back, Future<bool> Function() run, String done})? _review;
  bool get reviewing => _review != null;

  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';
  List<ProviderPaymentSummary> get _electronic => desk.summary == null ? const [] : desk.summary!.providers.sublist(0, desk.summary!.providers.length - 1);

  void enter(BuildContext c, int screen) {
    if (screen != 48) _review = null;
    Future<void> show(Future<bool> work) async {
      if (!await work && c.mounted && host.here(c) && desk.error != null) host.notice(c, desk.error!);
    }
    if (screen == 16) show(desk.loadSummary());
    if (screen == 17 && desk.canRefund) show(desk.loadRefunds());
    if (screen == 15 && desk.canWithdraw) show(desk.loadWithdrawals());
  }

  Widget value(String key, Text original) => paymentText(original, text(key));

  String text(String key) {
    final s = desk.summary, m = desk.match, g = desk.gate, r = desk.refund, slot = int.tryParse(key.split('-').last);
    if (key.startsWith('epay-day-name-') || key.startsWith('epay-day-amount-')) {
      final row = slot! < _electronic.length ? _electronic[slot] : null, name = key.startsWith('epay-day-name-');
      if (row == null) return slot > 0 ? '' : name ? s == null ? _waiting : 'الدفع الإلكتروني' : s == null ? '' : 'لا توجد عمليات اليوم';
      return name ? row.providerName : '${host.money(row.amount)} • ناجحة';
    }
    if (key.startsWith('epay-back-title-') || key.startsWith('epay-back-note-')) {
      final row = desk.waiting.skip(slot!).firstOrNull, title = key.startsWith('epay-back-title-');
      if (row == null) return slot > 0 ? '' : title ? desk.refunds == null ? _waiting : 'لا توجد طلبات معلقة' : desk.refunds == null ? '' : 'اضغط «السجل» لطلب جديد';
      return title ? _number('#${row.referenceNumber}') : '${host.money(row.amount)} • ${refundReasons[row.reasonCode] ?? row.reasonCode}';
    }
    return switch (key) {
      'settle-withdrawals-state' => !desk.canWithdraw ? 'خارج صلاحياتك' : desk.withdrawals == null ? _waiting
          : switch (desk.withdrawals!.where((w) => w.status == 'pending').length) { 0 => 'لا توجد طلبات معلقة', final n => 'بانتظار الاعتماد: $n' },
      'epay-day-cash' => s == null ? _waiting : host.money(s.providers.last.amount),
      'epay-day-failed' => s == null ? _waiting : 'اليوم: ${s.failedCount}',
      'epay-day-refunds' => s == null ? _waiting : 'بانتظار القرار: ${s.refundCount}',
      'epay-back-trip' => desk.payment != null ? '${_number(desk.payment!.reference)} • ${_kind(desk.payment!.kind)}' : r != null ? _number('#${r.referenceNumber}') : 'اختر العملية',
      'epay-back-amount' => switch (r?.amount ?? desk.amount) { final x? => host.money(x), _ => '—' },
      'epay-back-reason' => refundReasons[r?.reasonCode ?? desk.reason] ?? 'اختر السبب',
      'epay-back-method' => _ways[r?.refundMethod ?? desk.method] ?? '—',
      'epay-match-provider' => m?.providerName ?? '—', 'epay-match-internal' => m?.internalReference ?? '—', 'epay-match-external' => m?.providerReference ?? '—',
      'epay-match-amount' => m == null ? '—' : host.money(m.internalAmount), 'epay-match-provider-amount' => m == null ? '—' : host.money(m.providerAmount),
      'epay-match-state' => m == null ? '—' : _matchState(m.status),
      'epay-wait-reference' => r == null ? '—' : '#${r.referenceNumber}',
      'epay-switch-name' => g?.name ?? '—',
      'epay-switch-state' => g == null ? '—' : !g.enabled ? 'متوقفة' : g.status == 'available' ? 'متاحة' : 'غير متاحة',
      'epay-switch-mode' => g == null ? '—' : g.mode == 'sandbox' ? 'تجريبي: لا أموال حقيقية' : 'إنتاج',
      'epay-switch-last' => g == null ? '—' : g.lastReconciledAt == null ? 'لم تُعتمد بعد' : paymentDay(g.lastReconciledAt!),
      'epay-switch-rate' => g == null ? '—' : '${(g.successBasisPoints / 100).toStringAsFixed(1)}%',
      'control-confirm-operation' => desk.busy ? 'جارٍ التنفيذ' : _review?.title ?? '—',
      'control-confirm-reference' => _review?.reference ?? '—',
      'control-confirm-amount-label' => 'المبلغ',
      'control-confirm-amount' => _review?.amount ?? '—',
      'control-confirm-reason' => _review?.reason ?? '—',
      _ => '—',
    };
  }
  static String _matchState(String status) => switch (status) { 'matched' => 'متطابقة', 'approved' => 'معتمدة', 'mismatch' => 'غير متطابقة', _ => 'غير معروفة' };

  List<ScreenAction> actions(int screen, List<ScreenAction> original) => switch (screen) {
    16 => [for (final a in original) if (_dayRow(a.id) case final i) if (i < 0) a else if (i < _electronic.length)
      ScreenAction(a.id, _electronic[i].providerName, a.rect, a.target, visible: a.visible)],
    17 => [for (final a in original) if (_refundRow(a.id) case final i) if (i < 0) a else if (desk.waiting.skip(i).firstOrNull case final row?)
      ScreenAction(a.id, row.referenceNumber, a.rect, a.target, visible: a.visible)],
    34 when desk.payment != null => [...original,
      const ScreenAction('epay-back-amount', 'المبلغ', Rect.fromLTWH(20, 216, 350, 75), 34),
      const ScreenAction('epay-back-reason', 'السبب', Rect.fromLTWH(20, 307, 350, 75), 34),
      const ScreenAction('epay-back-method', 'طريقة الاسترداد', Rect.fromLTWH(20, 398, 350, 75), 34)],
    _ => original,
  };
  static int _dayRow(String id) => const ['control-16-fig-19:2294', 'control-16-fig-19:2296'].indexOf(id);
  static int _refundRow(String id) => const ['control-17-fig-19:2304', 'control-17-fig-19:2306'].indexOf(id);

  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    final t = a.target;
    if (t == null) return null;
    bool say(String text) { if (c.mounted && host.here(c)) host.notice(c, text); return true; }
    bool gone() => !c.mounted || !host.here(c);
    const denied = 'هذا الإجراء خارج صلاحياتك';
    if (screen == 28 && t == 16) return desk.may('pay-02.getPaymentOperationsSummary') ? false : say(denied);
    if (screen == 15 && a.id == 'control-15-fig-19:2292') return desk.canWithdraw ? _withdrawals(c) : say(denied);
    if (screen == 15 && t == 43) return desk.canMatch ? _matches(c, null) : null;
    if (screen == 25 && t == 74) return desk.canGate ? _gates(c) : say(denied);
    if (screen == 48 && _review != null) return _confirm(c);
    if (!const [16, 17, 34, 43, 56, 74].contains(screen)) return null;
    if (desk.busy) return true;
    switch (screen) {
      case 16:
        if (t == 17) return desk.canRefund ? false : say(denied);
        if (t == 42) return _failed(c);
        if (a.id == 'control-16-fig-19:2298') return say('النقد يُطابق مع تسويات الكباتن');
        final row = _dayRow(a.id);
        if (row < 0 || row >= _electronic.length) return true;
        return desk.canMatch ? _matches(c, _electronic[row].providerName) : say(denied);
      case 17:
        final row = _refundRow(a.id);
        if (row < 0) return _history(c);
        final r = desk.waiting.skip(row).firstOrNull;
        if (r == null) return true;
        desk.refund = r; desk.payment = null; desk.tell();
        return false;
      case 34:
        if (a.id == 'epay-back-amount') {
          final typed = await askForValue(c, 'المبلغ بالريال (حتى ${host.money(desk.left!)})', '${desk.amount!.minorUnits ~/ 100}');
          if (typed == null || gone()) return true;
          final value = readRials(typed);
          if (value == null || value.minorUnits > desk.left!.minorUnits) return say('اكتب مبلغًا لا يتجاوز ${host.money(desk.left!)}');
          desk.edit(amount: value); return true;
        }
        if (a.id == 'epay-back-reason') { desk.edit(reason: await chooseFrom(c, 'سبب الاسترداد', [for (final e in refundReasons.entries) (e.key, e.value)])); return true; }
        if (a.id == 'epay-back-method') { desk.edit(method: await chooseFrom(c, 'أين يعود المبلغ؟', [for (final e in _ways.entries) (e.key, e.value)])); return true; }
        return _refund(c);
      case 43:
        final m = desk.match;
        if (m == null) return true;
        if (m.status == 'approved') return say('اعتُمدت هذه المطابقة من قبل');
        if (m.status != 'matched') return say('المبلغان مختلفان. راجع مزود الدفع قبل الاعتماد');
        if (!desk.may('fin-01.decideReconciliation')) return say(denied);
        _review = (title: 'اعتماد مطابقة', reference: _number(m.internalReference), amount: host.money(m.internalAmount), reason: 'المبلغان متطابقان لدى ${m.providerName}',
          back: 43, run: desk.approveMatch, done: 'اعتُمدت المطابقة');
        return false;
      case 56:
        if (t == 28) { Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/28'); return true; }
        return desk.canMatch ? _matches(c, null) : say(denied);
      case 74:
        final g = desk.gate;
        if (g == null) return true;
        if (!desk.may('pay-02.updatePaymentProvider')) return say(denied);
        final answer = await confirmChange(c, g.enabled ? 'إيقاف ${g.name}' : 'تشغيل ${g.name}', [g.enabled ? 'لن يستطيع أحد بدء عملية جديدة عبر هذه البوابة. العمليات الجارية تكتمل.' : 'تظهر البوابة للراكب والكابتن من جديد.'],
            [('switch', g.enabled ? 'إيقاف' : 'تشغيل')]);
        if (answer == null || gone()) return true;
        return say(await desk.switchGate() ? desk.gate!.enabled ? 'البوابة تعمل الآن' : 'أُوقفت البوابة' : desk.error ?? 'تعذر تغيير البوابة');
    }
    return null;
  }

  Future<bool> _refund(BuildContext c) async {
    bool say(String text) { if (c.mounted && host.here(c)) host.notice(c, text); return true; }
    final r = desk.refund;
    if (r == null) {
      if (desk.payment == null) return true;
      if (desk.reason == null) return say('اختر سبب الاسترداد');
      if (!desk.may('pay-02.createRefund')) return say('هذا الإجراء خارج صلاحياتك');
      _review = (title: 'طلب استرداد', reference: _number(desk.payment!.reference), amount: host.money(desk.amount!), reason: '${refundReasons[desk.reason]} • يعتمده موظف آخر',
        back: 17, run: desk.createRefund, done: 'أُرسل الطلب. يعتمده موظف آخر');
      return false;
    }
    if (r.status != 'pending') return say('${refundState(r.status)}. لا إجراء متبقٍ');
    if (r.requesterId == desk.me) return say('أنت من طلب هذا الاسترداد. يلزم قرار موظف آخر');
    if (!desk.may('pay-02.decideRefund')) return say('هذا الإجراء خارج صلاحياتك');
    final answer = await _decision(c, 'قرار الاسترداد', 'اعتماد الاسترداد', refundRejections);
    if (answer == null || !c.mounted || !host.here(c)) return true;
    final no = answer.isEmpty ? null : answer;
    _review = (title: no == null ? 'اعتماد استرداد' : 'رفض استرداد', reference: _number('#${r.referenceNumber}'), amount: host.money(r.amount),
      reason: no == null ? '${refundReasons[r.reasonCode]} • إلى ${_ways[r.refundMethod] ?? 'العميل'}' : refundRejections[no]!, back: 17, run: () => desk.decideRefund(no), done: no == null ? 'اعتُمد الاسترداد' : 'رُفض الاسترداد');
    return false;
  }

  /// Empty means approve, otherwise the reason for refusing.
  Future<String?> _decision(BuildContext c, String title, String yes, Map<String, String> no) =>
      chooseFrom(c, title, [('', yes), for (final e in no.entries) (e.key, 'رفض • ${e.value}')]);

  Future<bool> _confirm(BuildContext c) async {
    if (desk.busy) return true;
    final review = _review!;
    final done = await review.run();
    if (!c.mounted || !host.here(c)) return true;
    if (!done) { host.notice(c, desk.error ?? 'تعذر تنفيذ الإجراء'); return true; }
    _review = null;
    host.notice(c, review.done);
    final navigator = Navigator.of(c);
    navigator.popUntil((r) => r.isFirst || r.settings.name == '/screen/${review.back}');
    // The provider still has to answer, so nothing here says the money is back yet.
    if (review.back == 17 && desk.refund?.status == 'approved') { navigator.pushNamed('/screen/56'); }
    else if (review.back != 43) { navigator.pushReplacementNamed('/screen/${review.back}'); }
    return true;
  }

  Future<bool> _withdrawals(BuildContext c) async {
    if (desk.busy) return true;
    final done = await desk.loadWithdrawals();
    if (!c.mounted || !host.here(c)) return true;
    if (!done) { host.notice(c, desk.error ?? 'طلبات السحب غير متاحة'); return true; }
    final rows = [...desk.withdrawals!.where((w) => w.status == 'pending'), ...desk.withdrawals!.where((w) => w.status != 'pending')];
    if (rows.isEmpty) { host.notice(c, 'لا توجد طلبات سحب بعد'); return true; }
    final w = await chooseFrom(c, 'طلبات السحب', [for (final w in rows) (w, '${w.captainName ?? 'كابتن دون اسم'} • ${host.money(w.amount)} • ${w.providerName ?? '—'} \u2066${w.maskedAccount ?? ''}\u2069 • ${withdrawalState(w.status)}')]);
    if (w == null || !c.mounted || !host.here(c)) return true;
    if (w.status != 'pending') { host.notice(c, '${withdrawalState(w.status)}. لا إجراء متبقٍ'); return true; }
    if (!desk.may('fin-01.decideWithdrawal')) { host.notice(c, 'هذا الإجراء خارج صلاحياتك'); return true; }
    final answer = await _decision(c, 'طلب ${w.captainName ?? 'الكابتن'}', 'اعتماد التحويل', withdrawalRejections);
    if (answer == null || !c.mounted || !host.here(c)) return true;
    final no = answer.isEmpty ? null : answer;
    desk.withdrawal = w;
    _review = (title: no == null ? 'اعتماد سحب' : 'رفض سحب', reference: '${_number('#${w.referenceNumber}')} • ${w.captainName ?? 'كابتن'}', amount: host.money(w.amount),
      reason: no == null ? 'إلى ${w.providerName ?? '—'} \u2066${w.maskedAccount ?? ''}\u2069' : withdrawalRejections[no]!, back: 15, run: () => desk.decideWithdrawal(no),
      done: no == null ? 'بدأ تحويل المبلغ إلى الكابتن' : 'رُفض الطلب وعاد المبلغ إلى محفظة الكابتن');
    host.go(c, 48);
    return true;
  }

  Future<bool> _matches(BuildContext c, String? provider) async {
    if (desk.busy) return true;
    final all = await desk.matches();
    if (!c.mounted || !host.here(c)) return true;
    final rows = [for (final m in all ?? const <Reconciliation>[]) if (provider == null || m.providerName == provider) m];
    if (rows.isEmpty) { host.notice(c, all == null ? desk.error ?? 'المطابقة غير متاحة' : 'لا توجد عمليات لدى المزود للمطابقة'); return true; }
    final m = await chooseFrom(c, 'مطابقة المدفوعات', [for (final m in rows) (m, '${m.providerName} • ${host.money(m.internalAmount)} • ${_number(m.internalReference)} • ${_matchState(m.status)}')]);
    if (m == null || !c.mounted || !host.here(c)) return true;
    desk.match = m; desk.tell(); host.go(c, 43);
    return true;
  }

  Future<bool> _gates(BuildContext c) async {
    if (desk.busy) return true;
    final rows = await desk.gates();
    if (!c.mounted || !host.here(c)) return true;
    if (rows == null || rows.isEmpty) { host.notice(c, desk.error ?? 'لا توجد بوابات دفع'); return true; }
    final g = await chooseFrom(c, 'بوابات الدفع', [for (final g in rows) (g, '${g.name} • ${g.enabled ? 'تعمل' : 'متوقفة'}')]);
    if (g == null || !c.mounted || !host.here(c)) return true;
    desk.gate = g; desk.tell(); host.go(c, 74);
    return true;
  }

  Future<bool> _failed(BuildContext c) async {
    if (!desk.may('pay-02.listPayments')) { host.notice(c, 'هذا الإجراء خارج صلاحياتك'); return true; }
    final done = await desk.loadPayments();
    if (!c.mounted || !host.here(c)) return true;
    final rows = desk.payments.where((p) => p.status == 'failed').toList();
    if (!done || rows.isEmpty) { host.notice(c, done ? 'لا توجد عمليات فاشلة' : desk.error ?? 'العمليات غير متاحة'); return true; }
    final p = await chooseFrom(c, 'عمليات لم تكتمل', [for (final p in rows) (p, '${_kind(p.kind)} • ${host.money(p.amount)} • ${p.providerName ?? '—'} • ${paymentDay(p.updatedAt)}')]);
    if (p != null && c.mounted && host.here(c)) host.notice(c, paymentFailure(p.failureCode));
    return true;
  }

  /// A new request, or what became of an earlier one.
  Future<bool> _history(BuildContext c) async {
    final row = await chooseFrom<Object>(c, 'سجل الاستردادات', [
      if (desk.may('pay-02.createRefund') && desk.may('pay-02.listPayments')) ('new', 'طلب استرداد جديد'),
      for (final r in desk.refunds ?? const <Refund>[]) if (r.status != 'pending') (r, '${_number('#${r.referenceNumber}')} • ${host.money(r.amount)} • ${refundState(r.status)}')]);
    if (row == null || !c.mounted || !host.here(c)) return true;
    if (row is Refund) { desk.refund = row; desk.payment = null; desk.tell(); host.go(c, 34); return true; }
    final done = await desk.loadPayments();
    if (!c.mounted || !host.here(c)) return true;
    // A wallet top-up is the rider's own balance, so only money paid for a trip is refunded.
    final paid = desk.payments.where((p) => p.status == 'succeeded' && (p.kind == 'fare' || p.kind == 'tip')).toList();
    if (!done || paid.isEmpty) { host.notice(c, done ? 'لا توجد دفعات إلكترونية قابلة للاسترداد' : desk.error ?? 'العمليات غير متاحة'); return true; }
    final p = await chooseFrom(c, 'اختر العملية', [for (final p in paid) (p, '${_kind(p.kind)} • ${host.money(p.amount)} • ${_number(p.reference)} • ${paymentDay(p.updatedAt)}')]);
    if (p == null || !c.mounted || !host.here(c)) return true;
    desk.begin(p); host.go(c, 34);
    return true;
  }
}
