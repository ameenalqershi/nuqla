// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class TopUpQuoteRequest {
  const TopUpQuoteRequest({required this.amount, required this.paymentMethodId});
  final Money amount;
  final String paymentMethodId;
  factory TopUpQuoteRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TopUpQuoteRequest", json);
    return TopUpQuoteRequest(
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    paymentMethodId: json["paymentMethodId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "amount": amount.toJson(),
    "paymentMethodId": paymentMethodId,
  };
    WireValidator.requireValid("TopUpQuoteRequest", json);
    return json;
  }
}

