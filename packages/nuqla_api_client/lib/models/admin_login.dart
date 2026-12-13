// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class AdminLogin {
  const AdminLogin({required this.email, required this.password, this.otpCode});
  final String email;
  final String password;
  final String? otpCode;
  factory AdminLogin.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AdminLogin", json);
    return AdminLogin(
    email: json["email"] as String,
    password: json["password"] as String,
    otpCode: json["otpCode"] == null ? null : json["otpCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "email": email,
    "password": password,
    if (otpCode != null) "otpCode": otpCode!,
  };
    WireValidator.requireValid("AdminLogin", json);
    return json;
  }
}

