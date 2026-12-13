// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'provider_payment_summary.dart';
final class PaymentOperationsSummary {
  const PaymentOperationsSummary({required this.providers, required this.failedCount, required this.refundCount});
  final List<ProviderPaymentSummary> providers;
  final int failedCount;
  final int refundCount;
  factory PaymentOperationsSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentOperationsSummary", json);
    return PaymentOperationsSummary(
    providers: (json["providers"] as List<dynamic>).map((e) => ProviderPaymentSummary.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    failedCount: json["failedCount"] as int,
    refundCount: json["refundCount"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "providers": providers.map((e) => e.toJson()).toList(growable: false),
    "failedCount": failedCount,
    "refundCount": refundCount,
  };
    WireValidator.requireValid("PaymentOperationsSummary", json);
    return json;
  }
}

