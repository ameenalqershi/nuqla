// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class RefundRequest {
  const RefundRequest({required this.paymentId, required this.amount, required this.reasonCode, required this.refundMethod});
  final String paymentId;
  final Money amount;
  final String reasonCode;
  final String refundMethod;
  factory RefundRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RefundRequest", json);
    return RefundRequest(
    paymentId: json["paymentId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    reasonCode: json["reasonCode"] as String,
    refundMethod: json["refundMethod"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "paymentId": paymentId,
    "amount": amount.toJson(),
    "reasonCode": reasonCode,
    "refundMethod": refundMethod,
  };
    WireValidator.requireValid("RefundRequest", json);
    return json;
  }
}

