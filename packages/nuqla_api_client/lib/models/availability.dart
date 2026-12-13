// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class Availability {
  const Availability({required this.state, this.homeDestination, this.breakUntil, this.homewardUntil, this.resumeMode});
  final String state;
  final GeoPoint? homeDestination;
  final DateTime? breakUntil;
  final DateTime? homewardUntil;
  final String? resumeMode;
  factory Availability.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Availability", json);
    return Availability(
    state: json["state"] as String,
    homeDestination: json["homeDestination"] == null ? null : GeoPoint.fromJson(json["homeDestination"] as Map<String, dynamic>),
    breakUntil: json["breakUntil"] == null ? null : DateTime.parse(json["breakUntil"] as String),
    homewardUntil: json["homewardUntil"] == null ? null : DateTime.parse(json["homewardUntil"] as String),
    resumeMode: json["resumeMode"] == null ? null : json["resumeMode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "state": state,
    if (homeDestination != null) "homeDestination": homeDestination!.toJson(),
    if (breakUntil != null) "breakUntil": breakUntil!.toUtc().toIso8601String(),
    if (homewardUntil != null) "homewardUntil": homewardUntil!.toUtc().toIso8601String(),
    if (resumeMode != null) "resumeMode": resumeMode!,
  };
    WireValidator.requireValid("Availability", json);
    return json;
  }
}

