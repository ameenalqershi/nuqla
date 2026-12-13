// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class ProviderPaymentSummary {
  const ProviderPaymentSummary({required this.providerName, required this.amount, required this.status});
  final String providerName;
  final Money amount;
  final String status;
  factory ProviderPaymentSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ProviderPaymentSummary", json);
    return ProviderPaymentSummary(
    providerName: json["providerName"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    status: json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "providerName": providerName,
    "amount": amount.toJson(),
    "status": status,
  };
    WireValidator.requireValid("ProviderPaymentSummary", json);
    return json;
  }
}

