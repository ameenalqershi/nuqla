// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class DispatchRuleInput {
  const DispatchRuleInput({required this.radiusMeters, required this.offerTimeoutSeconds, required this.maxAttempts, required this.etaWeightBasisPoints, required this.distanceWeightBasisPoints, required this.ratingWeightBasisPoints, required this.fairnessWeightBasisPoints});
  final int radiusMeters;
  final int offerTimeoutSeconds;
  final int maxAttempts;
  final int etaWeightBasisPoints;
  final int distanceWeightBasisPoints;
  final int ratingWeightBasisPoints;
  final int fairnessWeightBasisPoints;
  factory DispatchRuleInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DispatchRuleInput", json);
    return DispatchRuleInput(
    radiusMeters: json["radiusMeters"] as int,
    offerTimeoutSeconds: json["offerTimeoutSeconds"] as int,
    maxAttempts: json["maxAttempts"] as int,
    etaWeightBasisPoints: json["etaWeightBasisPoints"] as int,
    distanceWeightBasisPoints: json["distanceWeightBasisPoints"] as int,
    ratingWeightBasisPoints: json["ratingWeightBasisPoints"] as int,
    fairnessWeightBasisPoints: json["fairnessWeightBasisPoints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "radiusMeters": radiusMeters,
    "offerTimeoutSeconds": offerTimeoutSeconds,
    "maxAttempts": maxAttempts,
    "etaWeightBasisPoints": etaWeightBasisPoints,
    "distanceWeightBasisPoints": distanceWeightBasisPoints,
    "ratingWeightBasisPoints": ratingWeightBasisPoints,
    "fairnessWeightBasisPoints": fairnessWeightBasisPoints,
  };
    WireValidator.requireValid("DispatchRuleInput", json);
    return json;
  }
}

