// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class RiderReportSummary {
  const RiderReportSummary({required this.activeRiders, required this.newRiders, required this.retentionBasisPoints, required this.averageTrips, required this.complaints});
  final int activeRiders;
  final int newRiders;
  final int retentionBasisPoints;
  final double averageTrips;
  final int complaints;
  factory RiderReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RiderReportSummary", json);
    return RiderReportSummary(
    activeRiders: json["activeRiders"] as int,
    newRiders: json["newRiders"] as int,
    retentionBasisPoints: json["retentionBasisPoints"] as int,
    averageTrips: (json["averageTrips"] as num).toDouble(),
    complaints: json["complaints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "activeRiders": activeRiders,
    "newRiders": newRiders,
    "retentionBasisPoints": retentionBasisPoints,
    "averageTrips": averageTrips,
    "complaints": complaints,
  };
    WireValidator.requireValid("RiderReportSummary", json);
    return json;
  }
}

