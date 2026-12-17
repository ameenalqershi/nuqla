import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/session_desk.dart';

/// Payments as staff see them: the day, refunds, withdrawals, matching and the gateways.
final class PaymentOperations extends SessionDesk {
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

  Future<bool> loadSummary() => run((api) async {
    final s = await api.getPaymentOperationsSummary();
    return () => summary = s;
  });
  Future<bool> loadRefunds() => run((api) async {
    final all = await everyPage((c) async {
      final p = await api.listRefunds(cursor: c, limit: 100);
      return (p.items, p.nextCursor);
    });
    return () => refunds = List.unmodifiable(all);
  });
  Future<bool> loadWithdrawals() => run((api) async {
    final all = await everyPage((c) async {
      final p = await api.listWithdrawals(cursor: c, limit: 100);
      return (p.items, p.nextCursor);
    });
    return () => withdrawals = List.unmodifiable(all);
  });
  Future<bool> loadPayments() => run((api) async {
    final all = await everyPage((c) async {
      final p = await api.listPayments(cursor: c, limit: 100);
      return (p.items, p.nextCursor);
    }, pages: 3);
    return () => payments = List.unmodifiable(all);
  });
  Future<List<Reconciliation>?> matches() async {
    List<Reconciliation>? rows;
    await run((api) async {
      final all = await everyPage((c) async {
        final p = await api.listReconciliations(cursor: c, limit: 100);
        return (p.items, p.nextCursor);
      }, pages: 3);
      return () => rows = all;
    });
    return rows;
  }

  Future<List<PaymentProviderStatus>?> gates() async {
    List<PaymentProviderStatus>? rows;
    await run((api) async {
      final p = await api.listPaymentProviders(limit: 100);
      return () => rows = p.items;
    });
    return rows;
  }

  void begin(PaymentIntent p) {
    refund = null;
    payment = p;
    amount = _left(p);
    reason = null;
    method = 'original';
    tell();
  }

  static Money _left(PaymentIntent p) =>
      Money(minorUnits: p.amount.minorUnits - (p.refunded?.minorUnits ?? 0), currency: p.amount.currency);
  Money? get left => payment == null ? null : _left(payment!);
  void edit({Money? amount, String? reason, String? method}) {
    this.amount = amount ?? this.amount;
    this.reason = reason ?? this.reason;
    this.method = method ?? this.method;
    tell();
  }

  Future<bool> createRefund() {
    final p = payment!, sum = amount!, why = reason!, how = method!;
    return command(
      'refund:${p.id}:${sum.minorUnits}:$why:$how',
      (api, key) => api.createRefund(
        body: RefundRequest(paymentId: p.id, amount: sum, reasonCode: why, refundMethod: how),
        idempotencyKey: key,
      ),
      (r) {
        refund = r;
        payment = null;
      },
    );
  }

  Future<bool> decideRefund(String? rejection) {
    final r = refund!;
    return command(
      'refund-decision:${r.id}:${r.version}:$rejection',
      (api, key) => api.decideRefund(
        id: r.id,
        ifMatch: '${r.version}',
        idempotencyKey: key,
        body: Decision(decision: rejection == null ? 'approve' : 'reject', reasonCode: rejection),
      ),
      (x) => refund = x,
    );
  }

  Future<bool> decideWithdrawal(String? rejection) {
    final w = withdrawal!;
    return command(
      'withdrawal:${w.id}:${w.version}:$rejection',
      (api, key) => api.decideWithdrawal(
        id: w.id,
        ifMatch: '${w.version}',
        idempotencyKey: key,
        body: Decision(decision: rejection == null ? 'approve' : 'reject', reasonCode: rejection),
      ),
      (x) => withdrawal = x,
    );
  }

  Future<bool> approveMatch() {
    final m = match!;
    return command(
      'match:${m.id}:${m.version}',
      (api, key) => api.decideReconciliation(
        id: m.id,
        ifMatch: '${m.version}',
        idempotencyKey: key,
        body: const Decision(decision: 'approve'),
      ),
      (x) => match = x,
    );
  }

  Future<bool> switchGate() {
    final g = gate!;
    return command(
      'gate:${g.id}:${g.version}:${!g.enabled}',
      (api, key) => api.updatePaymentProvider(
        id: g.id,
        ifMatch: '${g.version}',
        idempotencyKey: key,
        body: PaymentProviderUpdate(enabled: !g.enabled, mode: g.mode),
      ),
      (x) => gate = x,
    );
  }

  @override
  void forget() {
    summary = null;
    refunds = null;
    withdrawals = null;
    payments = const [];
    refund = null;
    payment = null;
    amount = null;
    reason = null;
    method = null;
    withdrawal = null;
    match = null;
    gate = null;
  }
}
