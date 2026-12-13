// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class DispatchRule {
  const DispatchRule({required this.id, required this.radiusMeters, required this.offerTimeoutSeconds, required this.maxAttempts, required this.version, required this.etaWeightBasisPoints, required this.distanceWeightBasisPoints, required this.ratingWeightBasisPoints, required this.fairnessWeightBasisPoints});
  final String id;
  final int radiusMeters;
  final int offerTimeoutSeconds;
  final int maxAttempts;
  final int version;
  final int etaWeightBasisPoints;
  final int distanceWeightBasisPoints;
  final int ratingWeightBasisPoints;
  final int fairnessWeightBasisPoints;
  factory DispatchRule.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DispatchRule", json);
    return DispatchRule(
    id: json["id"] as String,
    radiusMeters: json["radiusMeters"] as int,
    offerTimeoutSeconds: json["offerTimeoutSeconds"] as int,
    maxAttempts: json["maxAttempts"] as int,
    version: json["version"] as int,
    etaWeightBasisPoints: json["etaWeightBasisPoints"] as int,
    distanceWeightBasisPoints: json["distanceWeightBasisPoints"] as int,
    ratingWeightBasisPoints: json["ratingWeightBasisPoints"] as int,
    fairnessWeightBasisPoints: json["fairnessWeightBasisPoints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "radiusMeters": radiusMeters,
    "offerTimeoutSeconds": offerTimeoutSeconds,
    "maxAttempts": maxAttempts,
    "version": version,
    "etaWeightBasisPoints": etaWeightBasisPoints,
    "distanceWeightBasisPoints": distanceWeightBasisPoints,
    "ratingWeightBasisPoints": ratingWeightBasisPoints,
    "fairnessWeightBasisPoints": fairnessWeightBasisPoints,
  };
    WireValidator.requireValid("DispatchRule", json);
    return json;
  }
}

