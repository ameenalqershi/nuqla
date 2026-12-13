// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ApprovalConfirmation {
  const ApprovalConfirmation({required this.decision, required this.commandDigest, this.reasonCode, this.notes});
  final String decision;
  final String commandDigest;
  final String? reasonCode;
  final String? notes;
  factory ApprovalConfirmation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ApprovalConfirmation", json);
    return ApprovalConfirmation(
    decision: json["decision"] as String,
    commandDigest: json["commandDigest"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "decision": decision,
    "commandDigest": commandDigest,
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("ApprovalConfirmation", json);
    return json;
  }
}

