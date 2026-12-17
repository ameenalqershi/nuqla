import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../payments/money_desk.dart';
import '../payments/payment_screens.dart' show paymentDay, paymentText;
import '../shared/change_confirmation.dart';
import '../staff/staff_sheets.dart' show chooseFrom;
import 'service_settings.dart' show AdminHost;

const riskAlerts = {'failed_top_ups': 'محاولات شحن فاشلة', 'duplicate_payment': 'دفع متكرر', 'quick_transfer': 'تحويل سريع بعد الشحن',
  'unusual_withdrawal': 'سحب غير معتاد', 'shared_payout_account': 'محفظة مشتركة', 'repeated_pair': 'رحلات متكررة مع الراكب نفسه'};
const riskReasons = {'confirmed_fraud': 'احتيال مؤكد', 'account_misuse': 'إساءة استخدام الحساب', 'agreed_trips': 'رحلات متفق عليها'};

final class RiskDesk extends MoneyDesk {
  RiskDesk(super.auth, super.client);
  List<FraudReview>? rows;
  FraudReview? selected;
  bool get canList => may('pay-02.listFraudReviews') && may('pay-02.getFraudReview');
  bool get canDecide => may('pay-02.decideFraudReview');
  int? get waiting => rows?.where((r) => r.status == 'pending').length;
  Future<bool> load() => run((api) async {
    final all = await everyPage((c) async { final p = await api.listFraudReviews(cursor: c, limit: 100); return (p.items, p.nextCursor); }, pages: 5);
    if (all.map((r) => r.id).toSet().length != all.length || !all.every((r) => validMoney(r.amount))) throw const FormatException('Invalid reviews');
    return () => rows = List.unmodifiable(all);
  });
  Future<bool> decide(String? reason) {
    final r = selected!;
    return command('risk:${r.id}:${r.version}:$reason', (api, key) => api.decideFraudReview(id: r.id, ifMatch: '${r.version}', idempotencyKey: key,
        body: Decision(decision: reason == null ? 'approve' : 'reject', reasonCode: reason)),
        (x) { selected = x; rows = [for (final r in rows ?? const <FraudReview>[]) r.id == x.id ? x : r]; });
  }
  @override
  void forget() { rows = null; selected = null; }
}

/// The original control 42, opened from «عمليات مشبوهة» on the safety centre.
final class RiskReviewScreens {
  RiskReviewScreens(this.desk, this.host);
  final RiskDesk desk;
  final AdminHost host;

  void enter(int screen) { if (screen == 20 && desk.canList) desk.load(); }

  static String _state(FraudReview r) => switch (r.status) { 'pending' => 'بانتظار المراجعة', 'approved' => 'سليمة', _ => 'مؤكدة • ${riskReasons[r.reasonCode] ?? 'مخالفة'}' };

  Widget value(String key, Text original) {
    final r = desk.selected;
    return paymentText(original, switch (key) {
      'safety-count-fraud' => !desk.canList ? 'خارج صلاحياتك' : switch (desk.waiting) { null => desk.busy ? 'جارٍ التحميل' : 'غير متاح', 0 => 'لا شيء للمراجعة', final n => '$n للمراجعة' },
      'risk-title' => r == null ? 'مراجعة العملية' : 'مراجعة العملية ⁦#${r.reference}⁩',
      'risk-type' => r == null ? '—' : riskAlerts[r.alertType] ?? 'تنبيه آخر',
      'risk-amount' => r == null ? '—' : host.money(r.amount),
      'risk-account' => r?.accountReference ?? '—',
      'risk-evidence' => r?.evidenceSummary ?? '—',
      'risk-state' => r == null ? '—' : desk.busy ? 'جارٍ الحفظ' : _state(r),
      _ => '—',
    });
  }

  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    bool gone() => !c.mounted || !host.here(c);
    bool say(String text) { if (!gone()) host.notice(c, text); return true; }
    if (screen == 20 && a.target == 42) {
      if (!desk.canList) return say('هذا الإجراء خارج صلاحياتك');
      if (desk.busy) return true;
      final done = await desk.load();
      if (gone()) return true;
      if (!done) return say(desk.error ?? 'المراجعات غير متاحة');
      if (desk.rows!.isEmpty) return say('لا توجد عمليات مشبوهة');
      final r = await chooseFrom(c, 'عمليات مشبوهة', [for (final r in desk.rows!) (r, '${riskAlerts[r.alertType] ?? 'تنبيه آخر'} • ${host.money(r.amount)} • ${_state(r)} • ${paymentDay(r.createdAt)}')]);
      if (r == null || gone()) return true;
      desk.selected = r; desk.tell(); host.go(c, 42);
      return true;
    }
    if (screen != 42 || a.target != 63) return null;
    final r = desk.selected;
    if (r == null || desk.busy) return true;
    if (r.status != 'pending') return say('${_state(r)}. اتُخذ القرار ${r.decidedAt == null ? '' : paymentDay(r.decidedAt!)}');
    if (!desk.canDecide) return say('هذا الإجراء خارج صلاحياتك');
    final answer = await chooseFrom(c, 'قرار المراجعة', [('', 'العملية سليمة'), for (final e in riskReasons.entries) (e.key, 'تأكيد الاشتباه • ${e.value}')]);
    if (answer == null || gone()) return true;
    final reason = answer.isEmpty ? null : answer;
    final sure = await confirmChange(c, 'تسجيل القرار', [reason == null ? 'العملية سليمة' : 'تأكيد الاشتباه: ${riskReasons[reason]}', r.evidenceSummary,
      reason == null ? 'تُغلق المراجعة.' : 'لا يوقف هذا الحساب. لتعليقه افتح ملف ${r.accountRole == 'captain' ? 'الكابتن' : 'العميل'}.'], [('save', 'حفظ القرار')]);
    if (sure == null || gone()) return true;
    return say(await desk.decide(reason) ? 'سُجل القرار' : desk.error ?? 'تعذر تسجيل القرار');
  }
}
