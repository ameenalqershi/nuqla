// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class TipRequest {
  const TipRequest({required this.tripId, required this.amount});
  final String tripId;
  final Money amount;
  factory TipRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TipRequest", json);
    return TipRequest(
    tripId: json["tripId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "amount": amount.toJson(),
  };
    WireValidator.requireValid("TipRequest", json);
    return json;
  }
}

