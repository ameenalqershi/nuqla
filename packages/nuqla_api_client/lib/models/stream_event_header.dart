// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class StreamEventHeader {
  const StreamEventHeader({required this.eventId, required this.streamId, required this.sequence, required this.occurredAt, required this.resourceVersion});
  final String eventId;
  final String streamId;
  final int sequence;
  final DateTime occurredAt;
  final int resourceVersion;
  factory StreamEventHeader.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StreamEventHeader", json);
    return StreamEventHeader(
    eventId: json["eventId"] as String,
    streamId: json["streamId"] as String,
    sequence: json["sequence"] as int,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
    resourceVersion: json["resourceVersion"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "eventId": eventId,
    "streamId": streamId,
    "sequence": sequence,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
    "resourceVersion": resourceVersion,
  };
    WireValidator.requireValid("StreamEventHeader", json);
    return json;
  }
}

