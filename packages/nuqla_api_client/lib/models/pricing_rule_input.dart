// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class PricingRuleInput {
  const PricingRuleInput({required this.baseFare, required this.perKm, required this.perMinute, required this.minimumFare, required this.waitingPerMinute, required this.peakMultiplierBasisPoints, required this.commissionBasisPoints, required this.effectiveFrom, required this.enabled});
  final Money baseFare;
  final Money perKm;
  final Money perMinute;
  final Money minimumFare;
  final Money waitingPerMinute;
  final int peakMultiplierBasisPoints;
  final int commissionBasisPoints;
  final DateTime effectiveFrom;
  final bool enabled;
  factory PricingRuleInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PricingRuleInput", json);
    return PricingRuleInput(
    baseFare: Money.fromJson(json["baseFare"] as Map<String, dynamic>),
    perKm: Money.fromJson(json["perKm"] as Map<String, dynamic>),
    perMinute: Money.fromJson(json["perMinute"] as Map<String, dynamic>),
    minimumFare: Money.fromJson(json["minimumFare"] as Map<String, dynamic>),
    waitingPerMinute: Money.fromJson(json["waitingPerMinute"] as Map<String, dynamic>),
    peakMultiplierBasisPoints: json["peakMultiplierBasisPoints"] as int,
    commissionBasisPoints: json["commissionBasisPoints"] as int,
    effectiveFrom: DateTime.parse(json["effectiveFrom"] as String),
    enabled: json["enabled"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "baseFare": baseFare.toJson(),
    "perKm": perKm.toJson(),
    "perMinute": perMinute.toJson(),
    "minimumFare": minimumFare.toJson(),
    "waitingPerMinute": waitingPerMinute.toJson(),
    "peakMultiplierBasisPoints": peakMultiplierBasisPoints,
    "commissionBasisPoints": commissionBasisPoints,
    "effectiveFrom": effectiveFrom.toUtc().toIso8601String(),
    "enabled": enabled,
  };
    WireValidator.requireValid("PricingRuleInput", json);
    return json;
  }
}

