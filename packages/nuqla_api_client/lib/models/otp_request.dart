// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class OtpRequest {
  const OtpRequest({required this.phone, required this.purpose, required this.role});
  final String phone;
  final String purpose;
  final String role;
  factory OtpRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("OtpRequest", json);
    return OtpRequest(
    phone: json["phone"] as String,
    purpose: json["purpose"] as String,
    role: json["role"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "phone": phone,
    "purpose": purpose,
    "role": role,
  };
    WireValidator.requireValid("OtpRequest", json);
    return json;
  }
}

