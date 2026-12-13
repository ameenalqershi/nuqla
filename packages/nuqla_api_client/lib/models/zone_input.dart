// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class ZoneInput {
  const ZoneInput({required this.name, required this.polygon, required this.enabled, required this.cityId, required this.priceMultiplierBasisPoints});
  final String name;
  final List<GeoPoint> polygon;
  final bool enabled;
  final String cityId;
  final int priceMultiplierBasisPoints;
  factory ZoneInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZoneInput", json);
    return ZoneInput(
    name: json["name"] as String,
    polygon: (json["polygon"] as List<dynamic>).map((e) => GeoPoint.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    enabled: json["enabled"] as bool,
    cityId: json["cityId"] as String,
    priceMultiplierBasisPoints: json["priceMultiplierBasisPoints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "name": name,
    "polygon": polygon.map((e) => e.toJson()).toList(growable: false),
    "enabled": enabled,
    "cityId": cityId,
    "priceMultiplierBasisPoints": priceMultiplierBasisPoints,
  };
    WireValidator.requireValid("ZoneInput", json);
    return json;
  }
}

