// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class GeoPoint {
  const GeoPoint({required this.latitude, required this.longitude});
  final double latitude;
  final double longitude;
  factory GeoPoint.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("GeoPoint", json);
    return GeoPoint(
    latitude: (json["latitude"] as num).toDouble(),
    longitude: (json["longitude"] as num).toDouble(),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "latitude": latitude,
    "longitude": longitude,
  };
    WireValidator.requireValid("GeoPoint", json);
    return json;
  }
}

