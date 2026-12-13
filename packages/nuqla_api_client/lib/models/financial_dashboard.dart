// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'daily_earnings.dart';
import 'money.dart';
final class FinancialDashboard {
  const FinancialDashboard({required this.revenue, required this.commission, required this.cash, required this.electronic, required this.cashBasisPoints, required this.electronicBasisPoints, required this.daily, required this.pendingSettlement, required this.paidSettlement, required this.reconciliationMismatchCount, required this.failedPayments, required this.pendingRefunds});
  final Money revenue;
  final Money commission;
  final Money cash;
  final Money electronic;
  final int cashBasisPoints;
  final int electronicBasisPoints;
  final List<DailyEarnings> daily;
  final Money pendingSettlement;
  final Money paidSettlement;
  final int reconciliationMismatchCount;
  final int failedPayments;
  final int pendingRefunds;
  factory FinancialDashboard.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FinancialDashboard", json);
    return FinancialDashboard(
    revenue: Money.fromJson(json["revenue"] as Map<String, dynamic>),
    commission: Money.fromJson(json["commission"] as Map<String, dynamic>),
    cash: Money.fromJson(json["cash"] as Map<String, dynamic>),
    electronic: Money.fromJson(json["electronic"] as Map<String, dynamic>),
    cashBasisPoints: json["cashBasisPoints"] as int,
    electronicBasisPoints: json["electronicBasisPoints"] as int,
    daily: (json["daily"] as List<dynamic>).map((e) => DailyEarnings.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    pendingSettlement: Money.fromJson(json["pendingSettlement"] as Map<String, dynamic>),
    paidSettlement: Money.fromJson(json["paidSettlement"] as Map<String, dynamic>),
    reconciliationMismatchCount: json["reconciliationMismatchCount"] as int,
    failedPayments: json["failedPayments"] as int,
    pendingRefunds: json["pendingRefunds"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "revenue": revenue.toJson(),
    "commission": commission.toJson(),
    "cash": cash.toJson(),
    "electronic": electronic.toJson(),
    "cashBasisPoints": cashBasisPoints,
    "electronicBasisPoints": electronicBasisPoints,
    "daily": daily.map((e) => e.toJson()).toList(growable: false),
    "pendingSettlement": pendingSettlement.toJson(),
    "paidSettlement": paidSettlement.toJson(),
    "reconciliationMismatchCount": reconciliationMismatchCount,
    "failedPayments": failedPayments,
    "pendingRefunds": pendingRefunds,
  };
    WireValidator.requireValid("FinancialDashboard", json);
    return json;
  }
}

