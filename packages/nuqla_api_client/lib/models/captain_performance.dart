// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'metric.dart';
import 'money.dart';
final class CaptainPerformance {
  const CaptainPerformance({this.rating, this.acceptanceBasisPoints, this.cancellationBasisPoints, this.completionBasisPoints, required this.todayTrips, required this.todayNet, this.acceptanceChangeBasisPoints, this.cancellationChangeBasisPoints, required this.daily, required this.from, required this.to, this.tier, this.tierTrips, this.nextTierTrips});
  final double? rating;
  final int? acceptanceBasisPoints;
  final int? cancellationBasisPoints;
  final int? completionBasisPoints;
  final int todayTrips;
  final Money todayNet;
  final int? acceptanceChangeBasisPoints;
  final int? cancellationChangeBasisPoints;
  final List<Metric> daily;
  final DateTime from;
  final DateTime to;
  final String? tier;
  final int? tierTrips;
  final int? nextTierTrips;
  factory CaptainPerformance.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainPerformance", json);
    return CaptainPerformance(
    rating: json["rating"] == null ? null : (json["rating"] as num).toDouble(),
    acceptanceBasisPoints: json["acceptanceBasisPoints"] == null ? null : json["acceptanceBasisPoints"] as int,
    cancellationBasisPoints: json["cancellationBasisPoints"] == null ? null : json["cancellationBasisPoints"] as int,
    completionBasisPoints: json["completionBasisPoints"] == null ? null : json["completionBasisPoints"] as int,
    todayTrips: json["todayTrips"] as int,
    todayNet: Money.fromJson(json["todayNet"] as Map<String, dynamic>),
    acceptanceChangeBasisPoints: json["acceptanceChangeBasisPoints"] == null ? null : json["acceptanceChangeBasisPoints"] as int,
    cancellationChangeBasisPoints: json["cancellationChangeBasisPoints"] == null ? null : json["cancellationChangeBasisPoints"] as int,
    daily: (json["daily"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
    tier: json["tier"] == null ? null : json["tier"] as String,
    tierTrips: json["tierTrips"] == null ? null : json["tierTrips"] as int,
    nextTierTrips: json["nextTierTrips"] == null ? null : json["nextTierTrips"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    if (rating != null) "rating": rating!,
    if (acceptanceBasisPoints != null) "acceptanceBasisPoints": acceptanceBasisPoints!,
    if (cancellationBasisPoints != null) "cancellationBasisPoints": cancellationBasisPoints!,
    if (completionBasisPoints != null) "completionBasisPoints": completionBasisPoints!,
    "todayTrips": todayTrips,
    "todayNet": todayNet.toJson(),
    if (acceptanceChangeBasisPoints != null) "acceptanceChangeBasisPoints": acceptanceChangeBasisPoints!,
    if (cancellationChangeBasisPoints != null) "cancellationChangeBasisPoints": cancellationChangeBasisPoints!,
    "daily": daily.map((e) => e.toJson()).toList(growable: false),
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
    if (tier != null) "tier": tier!,
    if (tierTrips != null) "tierTrips": tierTrips!,
    if (nextTierTrips != null) "nextTierTrips": nextTierTrips!,
  };
    WireValidator.requireValid("CaptainPerformance", json);
    return json;
  }
}

