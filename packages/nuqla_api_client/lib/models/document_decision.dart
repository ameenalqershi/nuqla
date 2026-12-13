// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class DocumentDecision {
  const DocumentDecision({required this.decision, this.reasonCode, this.reuploadInstructions});
  final String decision;
  final String? reasonCode;
  final String? reuploadInstructions;
  factory DocumentDecision.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DocumentDecision", json);
    return DocumentDecision(
    decision: json["decision"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    reuploadInstructions: json["reuploadInstructions"] == null ? null : json["reuploadInstructions"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "decision": decision,
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (reuploadInstructions != null) "reuploadInstructions": reuploadInstructions!,
  };
    WireValidator.requireValid("DocumentDecision", json);
    return json;
  }
}

