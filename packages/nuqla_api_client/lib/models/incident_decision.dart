// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class IncidentDecision {
  const IncidentDecision({required this.decision, this.assignedStaffId, required this.reasonCode, this.notes});
  final String decision;
  final String? assignedStaffId;
  final String reasonCode;
  final String? notes;
  factory IncidentDecision.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("IncidentDecision", json);
    return IncidentDecision(
    decision: json["decision"] as String,
    assignedStaffId: json["assignedStaffId"] == null ? null : json["assignedStaffId"] as String,
    reasonCode: json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "decision": decision,
    if (assignedStaffId != null) "assignedStaffId": assignedStaffId!,
    "reasonCode": reasonCode,
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("IncidentDecision", json);
    return json;
  }
}

