// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class Zone {
  const Zone({required this.id, required this.name, required this.polygon, required this.enabled, required this.version, required this.cityId, required this.priceMultiplierBasisPoints, this.demand});
  final String id;
  final String name;
  final List<GeoPoint> polygon;
  final bool enabled;
  final int version;
  final String cityId;
  final int priceMultiplierBasisPoints;
  final String? demand;
  factory Zone.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Zone", json);
    return Zone(
    id: json["id"] as String,
    name: json["name"] as String,
    polygon: (json["polygon"] as List<dynamic>).map((e) => GeoPoint.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    enabled: json["enabled"] as bool,
    version: json["version"] as int,
    cityId: json["cityId"] as String,
    priceMultiplierBasisPoints: json["priceMultiplierBasisPoints"] as int,
    demand: json["demand"] == null ? null : json["demand"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "name": name,
    "polygon": polygon.map((e) => e.toJson()).toList(growable: false),
    "enabled": enabled,
    "version": version,
    "cityId": cityId,
    "priceMultiplierBasisPoints": priceMultiplierBasisPoints,
    if (demand != null) "demand": demand!,
  };
    WireValidator.requireValid("Zone", json);
    return json;
  }
}

