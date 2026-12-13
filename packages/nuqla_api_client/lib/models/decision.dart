// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Decision {
  const Decision({required this.decision, this.reasonCode, this.notes});
  final String decision;
  final String? reasonCode;
  final String? notes;
  factory Decision.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Decision", json);
    return Decision(
    decision: json["decision"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "decision": decision,
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("Decision", json);
    return json;
  }
}

