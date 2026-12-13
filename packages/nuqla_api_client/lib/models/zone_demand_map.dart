// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'zone_demand.dart';
final class ZoneDemandMap {
  const ZoneDemandMap({required this.zones, required this.generatedAt});
  final List<ZoneDemand> zones;
  final DateTime generatedAt;
  factory ZoneDemandMap.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZoneDemandMap", json);
    return ZoneDemandMap(
    zones: (json["zones"] as List<dynamic>).map((e) => ZoneDemand.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    generatedAt: DateTime.parse(json["generatedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "zones": zones.map((e) => e.toJson()).toList(growable: false),
    "generatedAt": generatedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ZoneDemandMap", json);
    return json;
  }
}

