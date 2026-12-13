// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'daily_earnings.dart';
import 'forecast_zone.dart';
import 'zone_demand.dart';
final class DemandForecast {
  const DemandForecast({required this.cityId, required this.zones, this.peakFrom, this.peakTo, required this.recommendedCaptainCount, required this.generatedAt, required this.forecastZones, required this.historicalDaily});
  final String cityId;
  final List<ZoneDemand> zones;
  final DateTime? peakFrom;
  final DateTime? peakTo;
  final int recommendedCaptainCount;
  final DateTime generatedAt;
  final List<ForecastZone> forecastZones;
  final List<DailyEarnings> historicalDaily;
  factory DemandForecast.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DemandForecast", json);
    return DemandForecast(
    cityId: json["cityId"] as String,
    zones: (json["zones"] as List<dynamic>).map((e) => ZoneDemand.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    peakFrom: json["peakFrom"] == null ? null : DateTime.parse(json["peakFrom"] as String),
    peakTo: json["peakTo"] == null ? null : DateTime.parse(json["peakTo"] as String),
    recommendedCaptainCount: json["recommendedCaptainCount"] as int,
    generatedAt: DateTime.parse(json["generatedAt"] as String),
    forecastZones: (json["forecastZones"] as List<dynamic>).map((e) => ForecastZone.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    historicalDaily: (json["historicalDaily"] as List<dynamic>).map((e) => DailyEarnings.fromJson(e as Map<String, dynamic>)).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "cityId": cityId,
    "zones": zones.map((e) => e.toJson()).toList(growable: false),
    if (peakFrom != null) "peakFrom": peakFrom!.toUtc().toIso8601String(),
    if (peakTo != null) "peakTo": peakTo!.toUtc().toIso8601String(),
    "recommendedCaptainCount": recommendedCaptainCount,
    "generatedAt": generatedAt.toUtc().toIso8601String(),
    "forecastZones": forecastZones.map((e) => e.toJson()).toList(growable: false),
    "historicalDaily": historicalDaily.map((e) => e.toJson()).toList(growable: false),
  };
    WireValidator.requireValid("DemandForecast", json);
    return json;
  }
}

