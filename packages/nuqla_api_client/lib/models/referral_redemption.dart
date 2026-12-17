// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ReferralRedemption {
  const ReferralRedemption({required this.code});
  final String code;
  factory ReferralRedemption.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReferralRedemption", json);
    return ReferralRedemption(
    code: json["code"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "code": code,
  };
    WireValidator.requireValid("ReferralRedemption", json);
    return json;
  }
}

