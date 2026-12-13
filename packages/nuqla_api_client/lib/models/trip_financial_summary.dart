// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class TripFinancialSummary {
  const TripFinancialSummary({required this.tripId, required this.fare, required this.commission, required this.netEarnings, required this.cashCollected, required this.distanceMeters, required this.durationSeconds});
  final String tripId;
  final Money fare;
  final Money commission;
  final Money netEarnings;
  final Money cashCollected;
  final int distanceMeters;
  final int durationSeconds;
  factory TripFinancialSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripFinancialSummary", json);
    return TripFinancialSummary(
    tripId: json["tripId"] as String,
    fare: Money.fromJson(json["fare"] as Map<String, dynamic>),
    commission: Money.fromJson(json["commission"] as Map<String, dynamic>),
    netEarnings: Money.fromJson(json["netEarnings"] as Map<String, dynamic>),
    cashCollected: Money.fromJson(json["cashCollected"] as Map<String, dynamic>),
    distanceMeters: json["distanceMeters"] as int,
    durationSeconds: json["durationSeconds"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "fare": fare.toJson(),
    "commission": commission.toJson(),
    "netEarnings": netEarnings.toJson(),
    "cashCollected": cashCollected.toJson(),
    "distanceMeters": distanceMeters,
    "durationSeconds": durationSeconds,
  };
    WireValidator.requireValid("TripFinancialSummary", json);
    return json;
  }
}

