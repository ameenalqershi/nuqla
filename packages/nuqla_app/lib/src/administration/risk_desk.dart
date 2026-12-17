import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../shared/money_text.dart';
import '../authentication/application/session_desk.dart';

const riskAlerts = {
  'failed_top_ups': 'محاولات شحن فاشلة',
  'duplicate_payment': 'دفع متكرر',
  'quick_transfer': 'تحويل سريع بعد الشحن',
  'unusual_withdrawal': 'سحب غير معتاد',
  'shared_payout_account': 'محفظة مشتركة',
  'repeated_pair': 'رحلات متكررة مع الراكب نفسه',
};
const riskReasons = {
  'confirmed_fraud': 'احتيال مؤكد',
  'account_misuse': 'إساءة استخدام الحساب',
  'agreed_trips': 'رحلات متفق عليها',
};

final class RiskDesk extends SessionDesk {
  RiskDesk(super.auth, super.client);
  List<FraudReview>? rows;
  FraudReview? selected;
  bool get canList => may('pay-02.listFraudReviews') && may('pay-02.getFraudReview');
  bool get canDecide => may('pay-02.decideFraudReview');
  int? get waiting => rows?.where((r) => r.status == 'pending').length;
  Future<bool> load() => run((api) async {
    final all = await everyPage((c) async {
      final p = await api.listFraudReviews(cursor: c, limit: 100);
      return (p.items, p.nextCursor);
    }, pages: 5);
    if (all.map((r) => r.id).toSet().length != all.length || !all.every((r) => validMoney(r.amount)))
      throw const FormatException('Invalid reviews');
    return () => rows = List.unmodifiable(all);
  });
  Future<bool> decide(String? reason) {
    final r = selected!;
    return command(
      'risk:${r.id}:${r.version}:$reason',
      (api, key) => api.decideFraudReview(
        id: r.id,
        ifMatch: '${r.version}',
        idempotencyKey: key,
        body: Decision(decision: reason == null ? 'approve' : 'reject', reasonCode: reason),
      ),
      (x) {
        selected = x;
        rows = [for (final r in rows ?? const <FraudReview>[]) r.id == x.id ? x : r];
      },
    );
  }

  @override
  void forget() {
    rows = null;
    selected = null;
  }
}
