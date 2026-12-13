// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class IncidentAssignment {
  const IncidentAssignment({required this.staffId, this.reasonCode});
  final String staffId;
  final String? reasonCode;
  factory IncidentAssignment.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("IncidentAssignment", json);
    return IncidentAssignment(
    staffId: json["staffId"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "staffId": staffId,
    if (reasonCode != null) "reasonCode": reasonCode!,
  };
    WireValidator.requireValid("IncidentAssignment", json);
    return json;
  }
}

