// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class TripCashConfirmation {
  const TripCashConfirmation({required this.tripId, required this.amount, required this.confirmedAt});
  final String tripId;
  final Money amount;
  final DateTime confirmedAt;
  factory TripCashConfirmation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripCashConfirmation", json);
    return TripCashConfirmation(
    tripId: json["tripId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    confirmedAt: DateTime.parse(json["confirmedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "amount": amount.toJson(),
    "confirmedAt": confirmedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("TripCashConfirmation", json);
    return json;
  }
}

