// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class StaffActivationRequest {
  const StaffActivationRequest({required this.email, required this.activationCode, required this.password});
  final String email;
  final String activationCode;
  final String password;
  factory StaffActivationRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffActivationRequest", json);
    return StaffActivationRequest(
    email: json["email"] as String,
    activationCode: json["activationCode"] as String,
    password: json["password"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "email": email,
    "activationCode": activationCode,
    "password": password,
  };
    WireValidator.requireValid("StaffActivationRequest", json);
    return json;
  }
}

