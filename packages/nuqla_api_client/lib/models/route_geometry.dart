// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class RouteGeometry {
  const RouteGeometry({required this.points, required this.distanceMeters, required this.durationSeconds, required this.calculatedAt});
  final List<GeoPoint> points;
  final int distanceMeters;
  final int durationSeconds;
  final DateTime calculatedAt;
  factory RouteGeometry.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RouteGeometry", json);
    return RouteGeometry(
    points: (json["points"] as List<dynamic>).map((e) => GeoPoint.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    distanceMeters: json["distanceMeters"] as int,
    durationSeconds: json["durationSeconds"] as int,
    calculatedAt: DateTime.parse(json["calculatedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "points": points.map((e) => e.toJson()).toList(growable: false),
    "distanceMeters": distanceMeters,
    "durationSeconds": durationSeconds,
    "calculatedAt": calculatedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("RouteGeometry", json);
    return json;
  }
}

