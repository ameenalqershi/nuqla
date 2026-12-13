// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'stream_event_header.dart';
final class CaptainAvailabilityEvent {
  const CaptainAvailabilityEvent({required this.header, required this.captainId, required this.availability});
  final StreamEventHeader header;
  final String captainId;
  final String availability;
  factory CaptainAvailabilityEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainAvailabilityEvent", json);
    return CaptainAvailabilityEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    captainId: json["captainId"] as String,
    availability: json["availability"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "captainId": captainId,
    "availability": availability,
  };
    WireValidator.requireValid("CaptainAvailabilityEvent", json);
    return json;
  }
}

