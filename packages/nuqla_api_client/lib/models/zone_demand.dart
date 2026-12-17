// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class ZoneDemand {
  const ZoneDemand({required this.zoneId, required this.zoneName, required this.demand, required this.availableCaptains, required this.pendingTrips, this.center});
  final String zoneId;
  final String zoneName;
  final String demand;
  final int availableCaptains;
  final int pendingTrips;
  final GeoPoint? center;
  factory ZoneDemand.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZoneDemand", json);
    return ZoneDemand(
    zoneId: json["zoneId"] as String,
    zoneName: json["zoneName"] as String,
    demand: json["demand"] as String,
    availableCaptains: json["availableCaptains"] as int,
    pendingTrips: json["pendingTrips"] as int,
    center: json["center"] == null ? null : GeoPoint.fromJson(json["center"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "zoneId": zoneId,
    "zoneName": zoneName,
    "demand": demand,
    "availableCaptains": availableCaptains,
    "pendingTrips": pendingTrips,
    if (center != null) "center": center!.toJson(),
  };
    WireValidator.requireValid("ZoneDemand", json);
    return json;
  }
}

