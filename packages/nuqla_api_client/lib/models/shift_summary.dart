// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class ShiftSummary {
  const ShiftSummary({required this.tripCount, required this.onlineMinutes, required this.earnings, required this.from, required this.to});
  final int tripCount;
  final int onlineMinutes;
  final Money earnings;
  final DateTime from;
  final DateTime to;
  factory ShiftSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ShiftSummary", json);
    return ShiftSummary(
    tripCount: json["tripCount"] as int,
    onlineMinutes: json["onlineMinutes"] as int,
    earnings: Money.fromJson(json["earnings"] as Map<String, dynamic>),
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripCount": tripCount,
    "onlineMinutes": onlineMinutes,
    "earnings": earnings.toJson(),
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ShiftSummary", json);
    return json;
  }
}

