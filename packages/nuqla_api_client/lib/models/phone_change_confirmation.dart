// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class PhoneChangeConfirmation {
  const PhoneChangeConfirmation({required this.challengeId, required this.code});
  final String challengeId;
  final String code;
  factory PhoneChangeConfirmation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PhoneChangeConfirmation", json);
    return PhoneChangeConfirmation(
    challengeId: json["challengeId"] as String,
    code: json["code"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "challengeId": challengeId,
    "code": code,
  };
    WireValidator.requireValid("PhoneChangeConfirmation", json);
    return json;
  }
}

