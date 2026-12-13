// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class LocationUpdate {
  const LocationUpdate({required this.point, required this.recordedAt, required this.accuracyMeters, this.headingDegrees, this.speedMetersPerSecond, required this.sequence});
  final GeoPoint point;
  final DateTime recordedAt;
  final double accuracyMeters;
  final double? headingDegrees;
  final double? speedMetersPerSecond;
  final int sequence;
  factory LocationUpdate.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("LocationUpdate", json);
    return LocationUpdate(
    point: GeoPoint.fromJson(json["point"] as Map<String, dynamic>),
    recordedAt: DateTime.parse(json["recordedAt"] as String),
    accuracyMeters: (json["accuracyMeters"] as num).toDouble(),
    headingDegrees: json["headingDegrees"] == null ? null : (json["headingDegrees"] as num).toDouble(),
    speedMetersPerSecond: json["speedMetersPerSecond"] == null ? null : (json["speedMetersPerSecond"] as num).toDouble(),
    sequence: json["sequence"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "point": point.toJson(),
    "recordedAt": recordedAt.toUtc().toIso8601String(),
    "accuracyMeters": accuracyMeters,
    if (headingDegrees != null) "headingDegrees": headingDegrees!,
    if (speedMetersPerSecond != null) "speedMetersPerSecond": speedMetersPerSecond!,
    "sequence": sequence,
  };
    WireValidator.requireValid("LocationUpdate", json);
    return json;
  }
}

