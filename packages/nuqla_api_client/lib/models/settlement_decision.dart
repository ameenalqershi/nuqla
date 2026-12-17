// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class SettlementDecision {
  const SettlementDecision({required this.decision, this.reasonCode, this.payoutMethodId, this.externalReference, this.collectionMethod});
  final String decision;
  final String? reasonCode;
  final String? payoutMethodId;
  final String? externalReference;
  final String? collectionMethod;
  factory SettlementDecision.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SettlementDecision", json);
    return SettlementDecision(
    decision: json["decision"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    payoutMethodId: json["payoutMethodId"] == null ? null : json["payoutMethodId"] as String,
    externalReference: json["externalReference"] == null ? null : json["externalReference"] as String,
    collectionMethod: json["collectionMethod"] == null ? null : json["collectionMethod"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "decision": decision,
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (payoutMethodId != null) "payoutMethodId": payoutMethodId!,
    if (externalReference != null) "externalReference": externalReference!,
    if (collectionMethod != null) "collectionMethod": collectionMethod!,
  };
    WireValidator.requireValid("SettlementDecision", json);
    return json;
  }
}

