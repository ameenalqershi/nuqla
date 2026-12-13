// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class OtpChallenge {
  const OtpChallenge({required this.challengeId, required this.expiresAt, required this.resendAfter});
  final String challengeId;
  final DateTime expiresAt;
  final DateTime resendAfter;
  factory OtpChallenge.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("OtpChallenge", json);
    return OtpChallenge(
    challengeId: json["challengeId"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    resendAfter: DateTime.parse(json["resendAfter"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "challengeId": challengeId,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "resendAfter": resendAfter.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("OtpChallenge", json);
    return json;
  }
}

