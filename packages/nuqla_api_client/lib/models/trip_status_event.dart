// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class TripStatusEvent {
  const TripStatusEvent({required this.status, required this.occurredAt, this.eventKind});
  final String status;
  final DateTime occurredAt;
  final String? eventKind;
  factory TripStatusEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripStatusEvent", json);
    return TripStatusEvent(
    status: json["status"] as String,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
    eventKind: json["eventKind"] == null ? null : json["eventKind"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "status": status,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
    if (eventKind != null) "eventKind": eventKind!,
  };
    WireValidator.requireValid("TripStatusEvent", json);
    return json;
  }
}

