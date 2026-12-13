// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class TripReportSummary {
  const TripReportSummary({required this.totalTrips, required this.completedTrips, required this.completedBasisPoints, required this.cancelledTrips, required this.cancelledBasisPoints, required this.averagePickupSeconds, required this.averageFare, this.topCityName});
  final int totalTrips;
  final int completedTrips;
  final int completedBasisPoints;
  final int cancelledTrips;
  final int cancelledBasisPoints;
  final int averagePickupSeconds;
  final Money averageFare;
  final String? topCityName;
  factory TripReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripReportSummary", json);
    return TripReportSummary(
    totalTrips: json["totalTrips"] as int,
    completedTrips: json["completedTrips"] as int,
    completedBasisPoints: json["completedBasisPoints"] as int,
    cancelledTrips: json["cancelledTrips"] as int,
    cancelledBasisPoints: json["cancelledBasisPoints"] as int,
    averagePickupSeconds: json["averagePickupSeconds"] as int,
    averageFare: Money.fromJson(json["averageFare"] as Map<String, dynamic>),
    topCityName: json["topCityName"] == null ? null : json["topCityName"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "totalTrips": totalTrips,
    "completedTrips": completedTrips,
    "completedBasisPoints": completedBasisPoints,
    "cancelledTrips": cancelledTrips,
    "cancelledBasisPoints": cancelledBasisPoints,
    "averagePickupSeconds": averagePickupSeconds,
    "averageFare": averageFare.toJson(),
    if (topCityName != null) "topCityName": topCityName!,
  };
    WireValidator.requireValid("TripReportSummary", json);
    return json;
  }
}

