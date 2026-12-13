// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class PaymentReceipt {
  const PaymentReceipt({required this.paymentId, required this.reference, required this.amount, required this.fee, required this.total, this.providerName, required this.status, required this.occurredAt});
  final String paymentId;
  final String reference;
  final Money amount;
  final Money fee;
  final Money total;
  final String? providerName;
  final String status;
  final DateTime occurredAt;
  factory PaymentReceipt.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentReceipt", json);
    return PaymentReceipt(
    paymentId: json["paymentId"] as String,
    reference: json["reference"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    fee: Money.fromJson(json["fee"] as Map<String, dynamic>),
    total: Money.fromJson(json["total"] as Map<String, dynamic>),
    providerName: json["providerName"] == null ? null : json["providerName"] as String,
    status: json["status"] as String,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "paymentId": paymentId,
    "reference": reference,
    "amount": amount.toJson(),
    "fee": fee.toJson(),
    "total": total.toJson(),
    if (providerName != null) "providerName": providerName!,
    "status": status,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("PaymentReceipt", json);
    return json;
  }
}

