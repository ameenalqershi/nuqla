// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class HomewardMode {
  const HomewardMode({required this.destination, required this.until, required this.enabled});
  final GeoPoint destination;
  final DateTime until;
  final bool enabled;
  factory HomewardMode.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("HomewardMode", json);
    return HomewardMode(
    destination: GeoPoint.fromJson(json["destination"] as Map<String, dynamic>),
    until: DateTime.parse(json["until"] as String),
    enabled: json["enabled"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "destination": destination.toJson(),
    "until": until.toUtc().toIso8601String(),
    "enabled": enabled,
  };
    WireValidator.requireValid("HomewardMode", json);
    return json;
  }
}

