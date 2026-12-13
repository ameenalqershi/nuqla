// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class DispatchCandidate {
  const DispatchCandidate({required this.captainId, required this.displayName, required this.pickupEtaSeconds, required this.pickupDistanceMeters, this.rating, required this.available});
  final String captainId;
  final String displayName;
  final int pickupEtaSeconds;
  final int pickupDistanceMeters;
  final double? rating;
  final bool available;
  factory DispatchCandidate.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DispatchCandidate", json);
    return DispatchCandidate(
    captainId: json["captainId"] as String,
    displayName: json["displayName"] as String,
    pickupEtaSeconds: json["pickupEtaSeconds"] as int,
    pickupDistanceMeters: json["pickupDistanceMeters"] as int,
    rating: json["rating"] == null ? null : (json["rating"] as num).toDouble(),
    available: json["available"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "captainId": captainId,
    "displayName": displayName,
    "pickupEtaSeconds": pickupEtaSeconds,
    "pickupDistanceMeters": pickupDistanceMeters,
    if (rating != null) "rating": rating!,
    "available": available,
  };
    WireValidator.requireValid("DispatchCandidate", json);
    return json;
  }
}

