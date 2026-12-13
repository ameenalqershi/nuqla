// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class FraudReview {
  const FraudReview({required this.id, required this.reference, required this.alertType, required this.paymentId, required this.amount, required this.accountReference, required this.evidenceSummary, required this.status, required this.version});
  final String id;
  final String reference;
  final String alertType;
  final String paymentId;
  final Money amount;
  final String accountReference;
  final String evidenceSummary;
  final String status;
  final int version;
  factory FraudReview.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FraudReview", json);
    return FraudReview(
    id: json["id"] as String,
    reference: json["reference"] as String,
    alertType: json["alertType"] as String,
    paymentId: json["paymentId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    accountReference: json["accountReference"] as String,
    evidenceSummary: json["evidenceSummary"] as String,
    status: json["status"] as String,
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "reference": reference,
    "alertType": alertType,
    "paymentId": paymentId,
    "amount": amount.toJson(),
    "accountReference": accountReference,
    "evidenceSummary": evidenceSummary,
    "status": status,
    "version": version,
  };
    WireValidator.requireValid("FraudReview", json);
    return json;
  }
}

