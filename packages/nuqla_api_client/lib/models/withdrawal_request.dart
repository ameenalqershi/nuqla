// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class WithdrawalRequest {
  const WithdrawalRequest({required this.amount, required this.payoutMethodId});
  final Money amount;
  final String payoutMethodId;
  factory WithdrawalRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("WithdrawalRequest", json);
    return WithdrawalRequest(
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    payoutMethodId: json["payoutMethodId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "amount": amount.toJson(),
    "payoutMethodId": payoutMethodId,
  };
    WireValidator.requireValid("WithdrawalRequest", json);
    return json;
  }
}

