// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class PaymentReportSummary {
  const PaymentReportSummary({required this.successBasisPoints, required this.pendingCount, required this.failedCount, required this.refunds, required this.reconciliationMismatchCount});
  final int successBasisPoints;
  final int pendingCount;
  final int failedCount;
  final Money refunds;
  final int reconciliationMismatchCount;
  factory PaymentReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentReportSummary", json);
    return PaymentReportSummary(
    successBasisPoints: json["successBasisPoints"] as int,
    pendingCount: json["pendingCount"] as int,
    failedCount: json["failedCount"] as int,
    refunds: Money.fromJson(json["refunds"] as Map<String, dynamic>),
    reconciliationMismatchCount: json["reconciliationMismatchCount"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "successBasisPoints": successBasisPoints,
    "pendingCount": pendingCount,
    "failedCount": failedCount,
    "refunds": refunds.toJson(),
    "reconciliationMismatchCount": reconciliationMismatchCount,
  };
    WireValidator.requireValid("PaymentReportSummary", json);
    return json;
  }
}

