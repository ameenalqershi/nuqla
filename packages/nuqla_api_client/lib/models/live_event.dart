// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class LiveEvent {
  const LiveEvent({required this.eventId, required this.sequence, required this.occurredAt, required this.typeValue, required this.resourceId, required this.version});
  final String eventId;
  final int sequence;
  final DateTime occurredAt;
  final String typeValue;
  final String resourceId;
  final int version;
  factory LiveEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("LiveEvent", json);
    return LiveEvent(
    eventId: json["eventId"] as String,
    sequence: json["sequence"] as int,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
    typeValue: json["type"] as String,
    resourceId: json["resourceId"] as String,
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "eventId": eventId,
    "sequence": sequence,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
    "type": typeValue,
    "resourceId": resourceId,
    "version": version,
  };
    WireValidator.requireValid("LiveEvent", json);
    return json;
  }
}

