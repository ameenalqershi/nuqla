// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ZoneDemand {
  const ZoneDemand({required this.zoneId, required this.zoneName, required this.demand, required this.availableCaptains, required this.pendingTrips});
  final String zoneId;
  final String zoneName;
  final String demand;
  final int availableCaptains;
  final int pendingTrips;
  factory ZoneDemand.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZoneDemand", json);
    return ZoneDemand(
    zoneId: json["zoneId"] as String,
    zoneName: json["zoneName"] as String,
    demand: json["demand"] as String,
    availableCaptains: json["availableCaptains"] as int,
    pendingTrips: json["pendingTrips"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "zoneId": zoneId,
    "zoneName": zoneName,
    "demand": demand,
    "availableCaptains": availableCaptains,
    "pendingTrips": pendingTrips,
  };
    WireValidator.requireValid("ZoneDemand", json);
    return json;
  }
}

