// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ForecastZone {
  const ForecastZone({required this.zoneId, required this.zoneName, required this.demand, required this.peakAt});
  final String zoneId;
  final String zoneName;
  final String demand;
  final DateTime peakAt;
  factory ForecastZone.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ForecastZone", json);
    return ForecastZone(
    zoneId: json["zoneId"] as String,
    zoneName: json["zoneName"] as String,
    demand: json["demand"] as String,
    peakAt: DateTime.parse(json["peakAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "zoneId": zoneId,
    "zoneName": zoneName,
    "demand": demand,
    "peakAt": peakAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ForecastZone", json);
    return json;
  }
}

