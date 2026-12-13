// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'location_update.dart';
import 'stream_event_header.dart';
final class TripLocationEvent {
  const TripLocationEvent({required this.header, required this.tripId, required this.location});
  final StreamEventHeader header;
  final String tripId;
  final LocationUpdate location;
  factory TripLocationEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripLocationEvent", json);
    return TripLocationEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    tripId: json["tripId"] as String,
    location: LocationUpdate.fromJson(json["location"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "tripId": tripId,
    "location": location.toJson(),
  };
    WireValidator.requireValid("TripLocationEvent", json);
    return json;
  }
}

