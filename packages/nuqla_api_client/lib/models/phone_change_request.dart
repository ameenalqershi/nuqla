// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class PhoneChangeRequest {
  const PhoneChangeRequest({required this.newPhone});
  final String newPhone;
  factory PhoneChangeRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PhoneChangeRequest", json);
    return PhoneChangeRequest(
    newPhone: json["newPhone"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "newPhone": newPhone,
  };
    WireValidator.requireValid("PhoneChangeRequest", json);
    return json;
  }
}

