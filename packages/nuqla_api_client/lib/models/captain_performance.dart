// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'metric.dart';
final class CaptainPerformance {
  const CaptainPerformance({required this.rating, required this.acceptanceBasisPoints, required this.cancellationBasisPoints, required this.completionBasisPoints, this.acceptanceChangeBasisPoints, this.cancellationChangeBasisPoints, required this.daily, required this.from, required this.to});
  final double rating;
  final int acceptanceBasisPoints;
  final int cancellationBasisPoints;
  final int completionBasisPoints;
  final int? acceptanceChangeBasisPoints;
  final int? cancellationChangeBasisPoints;
  final List<Metric> daily;
  final DateTime from;
  final DateTime to;
  factory CaptainPerformance.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainPerformance", json);
    return CaptainPerformance(
    rating: (json["rating"] as num).toDouble(),
    acceptanceBasisPoints: json["acceptanceBasisPoints"] as int,
    cancellationBasisPoints: json["cancellationBasisPoints"] as int,
    completionBasisPoints: json["completionBasisPoints"] as int,
    acceptanceChangeBasisPoints: json["acceptanceChangeBasisPoints"] == null ? null : json["acceptanceChangeBasisPoints"] as int,
    cancellationChangeBasisPoints: json["cancellationChangeBasisPoints"] == null ? null : json["cancellationChangeBasisPoints"] as int,
    daily: (json["daily"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "rating": rating,
    "acceptanceBasisPoints": acceptanceBasisPoints,
    "cancellationBasisPoints": cancellationBasisPoints,
    "completionBasisPoints": completionBasisPoints,
    if (acceptanceChangeBasisPoints != null) "acceptanceChangeBasisPoints": acceptanceChangeBasisPoints!,
    if (cancellationChangeBasisPoints != null) "cancellationChangeBasisPoints": cancellationChangeBasisPoints!,
    "daily": daily.map((e) => e.toJson()).toList(growable: false),
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("CaptainPerformance", json);
    return json;
  }
}

