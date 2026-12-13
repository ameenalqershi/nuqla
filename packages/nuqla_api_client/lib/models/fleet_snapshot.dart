// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'zone_demand.dart';
final class FleetSnapshot {
  const FleetSnapshot({required this.available, required this.busy, required this.offline, required this.zones, required this.observedAt});
  final int available;
  final int busy;
  final int offline;
  final List<ZoneDemand> zones;
  final DateTime observedAt;
  factory FleetSnapshot.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FleetSnapshot", json);
    return FleetSnapshot(
    available: json["available"] as int,
    busy: json["busy"] as int,
    offline: json["offline"] as int,
    zones: (json["zones"] as List<dynamic>).map((e) => ZoneDemand.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    observedAt: DateTime.parse(json["observedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "available": available,
    "busy": busy,
    "offline": offline,
    "zones": zones.map((e) => e.toJson()).toList(growable: false),
    "observedAt": observedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("FleetSnapshot", json);
    return json;
  }
}

