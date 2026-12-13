// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'location_update.dart';
final class CaptainLocation {
  const CaptainLocation({required this.captainId, required this.location, required this.availability});
  final String captainId;
  final LocationUpdate location;
  final String availability;
  factory CaptainLocation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainLocation", json);
    return CaptainLocation(
    captainId: json["captainId"] as String,
    location: LocationUpdate.fromJson(json["location"] as Map<String, dynamic>),
    availability: json["availability"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "captainId": captainId,
    "location": location.toJson(),
    "availability": availability,
  };
    WireValidator.requireValid("CaptainLocation", json);
    return json;
  }
}

