// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'route_geometry.dart';
final class TripRoute {
  const TripRoute({required this.tripId, required this.route, required this.remainingDistanceMeters, required this.remainingSeconds, required this.version});
  final String tripId;
  final RouteGeometry route;
  final int remainingDistanceMeters;
  final int remainingSeconds;
  final int version;
  factory TripRoute.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripRoute", json);
    return TripRoute(
    tripId: json["tripId"] as String,
    route: RouteGeometry.fromJson(json["route"] as Map<String, dynamic>),
    remainingDistanceMeters: json["remainingDistanceMeters"] as int,
    remainingSeconds: json["remainingSeconds"] as int,
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "route": route.toJson(),
    "remainingDistanceMeters": remainingDistanceMeters,
    "remainingSeconds": remainingSeconds,
    "version": version,
  };
    WireValidator.requireValid("TripRoute", json);
    return json;
  }
}

