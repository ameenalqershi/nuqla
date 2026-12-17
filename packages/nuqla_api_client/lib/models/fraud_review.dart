// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class FraudReview {
  const FraudReview({required this.id, required this.reference, required this.alertType, required this.paymentId, required this.amount, required this.accountReference, required this.evidenceSummary, required this.status, required this.version, required this.accountId, required this.accountRole, required this.createdAt, this.reasonCode, this.decidedAt});
  final String id;
  final String reference;
  final String alertType;
  final String paymentId;
  final Money amount;
  final String accountReference;
  final String evidenceSummary;
  final String status;
  final int version;
  final String accountId;
  final String accountRole;
  final DateTime createdAt;
  final String? reasonCode;
  final DateTime? decidedAt;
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
    accountId: json["accountId"] as String,
    accountRole: json["accountRole"] as String,
    createdAt: DateTime.parse(json["createdAt"] as String),
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    decidedAt: json["decidedAt"] == null ? null : DateTime.parse(json["decidedAt"] as String),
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
    "accountId": accountId,
    "accountRole": accountRole,
    "createdAt": createdAt.toUtc().toIso8601String(),
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (decidedAt != null) "decidedAt": decidedAt!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("FraudReview", json);
    return json;
  }
}

