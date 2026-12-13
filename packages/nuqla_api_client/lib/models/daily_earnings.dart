// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class DailyEarnings {
  const DailyEarnings({required this.day, required this.amount, required this.trips, required this.onlineMinutes});
  final String day;
  final Money amount;
  final int trips;
  final int onlineMinutes;
  factory DailyEarnings.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DailyEarnings", json);
    return DailyEarnings(
    day: json["day"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    trips: json["trips"] as int,
    onlineMinutes: json["onlineMinutes"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "day": day,
    "amount": amount.toJson(),
    "trips": trips,
    "onlineMinutes": onlineMinutes,
  };
    WireValidator.requireValid("DailyEarnings", json);
    return json;
  }
}

