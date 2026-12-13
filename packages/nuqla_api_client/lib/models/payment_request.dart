// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class PaymentRequest {
  const PaymentRequest({required this.tripId, required this.paymentMethodId, required this.amount});
  final String tripId;
  final String paymentMethodId;
  final Money amount;
  factory PaymentRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentRequest", json);
    return PaymentRequest(
    tripId: json["tripId"] as String,
    paymentMethodId: json["paymentMethodId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "paymentMethodId": paymentMethodId,
    "amount": amount.toJson(),
  };
    WireValidator.requireValid("PaymentRequest", json);
    return json;
  }
}

