// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class ExpenseSummary {
  const ExpenseSummary({required this.totalExpenses, required this.netAfterExpenses, required this.from, required this.to});
  final Money totalExpenses;
  final Money netAfterExpenses;
  final DateTime from;
  final DateTime to;
  factory ExpenseSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ExpenseSummary", json);
    return ExpenseSummary(
    totalExpenses: Money.fromJson(json["totalExpenses"] as Map<String, dynamic>),
    netAfterExpenses: Money.fromJson(json["netAfterExpenses"] as Map<String, dynamic>),
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "totalExpenses": totalExpenses.toJson(),
    "netAfterExpenses": netAfterExpenses.toJson(),
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ExpenseSummary", json);
    return json;
  }
}

