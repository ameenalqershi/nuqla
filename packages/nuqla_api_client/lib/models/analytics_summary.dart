// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'metric.dart';
final class AnalyticsSummary {
  const AnalyticsSummary({required this.completionBasisPoints, required this.completionChangeBasisPoints, required this.averageWaitSeconds, required this.waitChangeSeconds, required this.cancellationBasisPoints, required this.cancellationChangeBasisPoints, required this.satisfactionRating, required this.daily, this.peakFrom, this.peakTo});
  final int completionBasisPoints;
  final int completionChangeBasisPoints;
  final int averageWaitSeconds;
  final int waitChangeSeconds;
  final int cancellationBasisPoints;
  final int cancellationChangeBasisPoints;
  final double satisfactionRating;
  final List<Metric> daily;
  final DateTime? peakFrom;
  final DateTime? peakTo;
  factory AnalyticsSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AnalyticsSummary", json);
    return AnalyticsSummary(
    completionBasisPoints: json["completionBasisPoints"] as int,
    completionChangeBasisPoints: json["completionChangeBasisPoints"] as int,
    averageWaitSeconds: json["averageWaitSeconds"] as int,
    waitChangeSeconds: json["waitChangeSeconds"] as int,
    cancellationBasisPoints: json["cancellationBasisPoints"] as int,
    cancellationChangeBasisPoints: json["cancellationChangeBasisPoints"] as int,
    satisfactionRating: (json["satisfactionRating"] as num).toDouble(),
    daily: (json["daily"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    peakFrom: json["peakFrom"] == null ? null : DateTime.parse(json["peakFrom"] as String),
    peakTo: json["peakTo"] == null ? null : DateTime.parse(json["peakTo"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "completionBasisPoints": completionBasisPoints,
    "completionChangeBasisPoints": completionChangeBasisPoints,
    "averageWaitSeconds": averageWaitSeconds,
    "waitChangeSeconds": waitChangeSeconds,
    "cancellationBasisPoints": cancellationBasisPoints,
    "cancellationChangeBasisPoints": cancellationChangeBasisPoints,
    "satisfactionRating": satisfactionRating,
    "daily": daily.map((e) => e.toJson()).toList(growable: false),
    if (peakFrom != null) "peakFrom": peakFrom!.toUtc().toIso8601String(),
    if (peakTo != null) "peakTo": peakTo!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("AnalyticsSummary", json);
    return json;
  }
}

