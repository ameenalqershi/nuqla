// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class AuditEvent {
  const AuditEvent({required this.id, required this.actorId, required this.action, required this.resourceType, this.resourceId, required this.occurredAt, required this.correlationId, required this.actorDisplayName});
  final String id;
  final String actorId;
  final String action;
  final String resourceType;
  final String? resourceId;
  final DateTime occurredAt;
  final String correlationId;
  final String actorDisplayName;
  factory AuditEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AuditEvent", json);
    return AuditEvent(
    id: json["id"] as String,
    actorId: json["actorId"] as String,
    action: json["action"] as String,
    resourceType: json["resourceType"] as String,
    resourceId: json["resourceId"] == null ? null : json["resourceId"] as String,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
    correlationId: json["correlationId"] as String,
    actorDisplayName: json["actorDisplayName"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "actorId": actorId,
    "action": action,
    "resourceType": resourceType,
    if (resourceId != null) "resourceId": resourceId!,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
    "correlationId": correlationId,
    "actorDisplayName": actorDisplayName,
  };
    WireValidator.requireValid("AuditEvent", json);
    return json;
  }
}

