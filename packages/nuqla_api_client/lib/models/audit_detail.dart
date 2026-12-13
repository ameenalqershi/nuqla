// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'audit_event.dart';
final class AuditDetail {
  const AuditDetail({required this.event, required this.actorDisplayName, this.previousValue, this.newValue});
  final AuditEvent event;
  final String actorDisplayName;
  final String? previousValue;
  final String? newValue;
  factory AuditDetail.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AuditDetail", json);
    return AuditDetail(
    event: AuditEvent.fromJson(json["event"] as Map<String, dynamic>),
    actorDisplayName: json["actorDisplayName"] as String,
    previousValue: json["previousValue"] == null ? null : json["previousValue"] as String,
    newValue: json["newValue"] == null ? null : json["newValue"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "event": event.toJson(),
    "actorDisplayName": actorDisplayName,
    if (previousValue != null) "previousValue": previousValue!,
    if (newValue != null) "newValue": newValue!,
  };
    WireValidator.requireValid("AuditDetail", json);
    return json;
  }
}

