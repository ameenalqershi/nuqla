// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class SharedTripSnapshot {
  const SharedTripSnapshot({required this.status, this.location, this.destination, this.etaSeconds, required this.updatedAt, required this.expiresAt});
  final String status;
  final GeoPoint? location;
  final GeoPoint? destination;
  final int? etaSeconds;
  final DateTime updatedAt;
  final DateTime expiresAt;
  factory SharedTripSnapshot.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SharedTripSnapshot", json);
    return SharedTripSnapshot(
    status: json["status"] as String,
    location: json["location"] == null ? null : GeoPoint.fromJson(json["location"] as Map<String, dynamic>),
    destination: json["destination"] == null ? null : GeoPoint.fromJson(json["destination"] as Map<String, dynamic>),
    etaSeconds: json["etaSeconds"] == null ? null : json["etaSeconds"] as int,
    updatedAt: DateTime.parse(json["updatedAt"] as String),
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "status": status,
    if (location != null) "location": location!.toJson(),
    if (destination != null) "destination": destination!.toJson(),
    if (etaSeconds != null) "etaSeconds": etaSeconds!,
    "updatedAt": updatedAt.toUtc().toIso8601String(),
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("SharedTripSnapshot", json);
    return json;
  }
}

