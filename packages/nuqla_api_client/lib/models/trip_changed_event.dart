// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'stream_event_header.dart';
final class TripChangedEvent {
  const TripChangedEvent({required this.header, required this.tripId, required this.status});
  final StreamEventHeader header;
  final String tripId;
  final String status;
  factory TripChangedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripChangedEvent", json);
    return TripChangedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    tripId: json["tripId"] as String,
    status: json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "tripId": tripId,
    "status": status,
  };
    WireValidator.requireValid("TripChangedEvent", json);
    return json;
  }
}

