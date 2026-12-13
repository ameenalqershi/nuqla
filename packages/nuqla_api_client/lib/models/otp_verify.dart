// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class OtpVerify {
  const OtpVerify({required this.challengeId, required this.code});
  final String challengeId;
  final String code;
  factory OtpVerify.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("OtpVerify", json);
    return OtpVerify(
    challengeId: json["challengeId"] as String,
    code: json["code"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "challengeId": challengeId,
    "code": code,
  };
    WireValidator.requireValid("OtpVerify", json);
    return json;
  }
}

