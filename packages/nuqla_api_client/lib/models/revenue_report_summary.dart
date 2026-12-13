// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class RevenueReportSummary {
  const RevenueReportSummary({required this.grossRevenue, required this.commission, required this.captainPayable, required this.electronicBasisPoints, required this.cashBasisPoints, required this.refunds});
  final Money grossRevenue;
  final Money commission;
  final Money captainPayable;
  final int electronicBasisPoints;
  final int cashBasisPoints;
  final Money refunds;
  factory RevenueReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RevenueReportSummary", json);
    return RevenueReportSummary(
    grossRevenue: Money.fromJson(json["grossRevenue"] as Map<String, dynamic>),
    commission: Money.fromJson(json["commission"] as Map<String, dynamic>),
    captainPayable: Money.fromJson(json["captainPayable"] as Map<String, dynamic>),
    electronicBasisPoints: json["electronicBasisPoints"] as int,
    cashBasisPoints: json["cashBasisPoints"] as int,
    refunds: Money.fromJson(json["refunds"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "grossRevenue": grossRevenue.toJson(),
    "commission": commission.toJson(),
    "captainPayable": captainPayable.toJson(),
    "electronicBasisPoints": electronicBasisPoints,
    "cashBasisPoints": cashBasisPoints,
    "refunds": refunds.toJson(),
  };
    WireValidator.requireValid("RevenueReportSummary", json);
    return json;
  }
}

