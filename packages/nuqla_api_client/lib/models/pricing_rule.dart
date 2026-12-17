// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
import 'pricing_proposal.dart';
final class PricingRule {
  const PricingRule({required this.id, required this.zoneId, required this.categoryId, required this.baseFare, required this.perKm, required this.perMinute, required this.minimumFare, required this.commissionBasisPoints, required this.enabled, required this.version, required this.waitingPerMinute, required this.peakMultiplierBasisPoints, required this.effectiveFrom, this.pendingChange, this.zoneName});
  final String id;
  final String zoneId;
  final String categoryId;
  final Money baseFare;
  final Money perKm;
  final Money perMinute;
  final Money minimumFare;
  final int commissionBasisPoints;
  final bool enabled;
  final int version;
  final Money waitingPerMinute;
  final int peakMultiplierBasisPoints;
  final DateTime effectiveFrom;
  final PricingProposal? pendingChange;
  final String? zoneName;
  factory PricingRule.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PricingRule", json);
    return PricingRule(
    id: json["id"] as String,
    zoneId: json["zoneId"] as String,
    categoryId: json["categoryId"] as String,
    baseFare: Money.fromJson(json["baseFare"] as Map<String, dynamic>),
    perKm: Money.fromJson(json["perKm"] as Map<String, dynamic>),
    perMinute: Money.fromJson(json["perMinute"] as Map<String, dynamic>),
    minimumFare: Money.fromJson(json["minimumFare"] as Map<String, dynamic>),
    commissionBasisPoints: json["commissionBasisPoints"] as int,
    enabled: json["enabled"] as bool,
    version: json["version"] as int,
    waitingPerMinute: Money.fromJson(json["waitingPerMinute"] as Map<String, dynamic>),
    peakMultiplierBasisPoints: json["peakMultiplierBasisPoints"] as int,
    effectiveFrom: DateTime.parse(json["effectiveFrom"] as String),
    pendingChange: json["pendingChange"] == null ? null : PricingProposal.fromJson(json["pendingChange"] as Map<String, dynamic>),
    zoneName: json["zoneName"] == null ? null : json["zoneName"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "zoneId": zoneId,
    "categoryId": categoryId,
    "baseFare": baseFare.toJson(),
    "perKm": perKm.toJson(),
    "perMinute": perMinute.toJson(),
    "minimumFare": minimumFare.toJson(),
    "commissionBasisPoints": commissionBasisPoints,
    "enabled": enabled,
    "version": version,
    "waitingPerMinute": waitingPerMinute.toJson(),
    "peakMultiplierBasisPoints": peakMultiplierBasisPoints,
    "effectiveFrom": effectiveFrom.toUtc().toIso8601String(),
    if (pendingChange != null) "pendingChange": pendingChange!.toJson(),
    if (zoneName != null) "zoneName": zoneName!,
  };
    WireValidator.requireValid("PricingRule", json);
    return json;
  }
}

