// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class UpdateProfile {
  const UpdateProfile({required this.fullName, this.email, this.emergencyPhone});
  final String fullName;
  final String? email;
  final String? emergencyPhone;
  factory UpdateProfile.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("UpdateProfile", json);
    return UpdateProfile(
    fullName: json["fullName"] as String,
    email: json["email"] == null ? null : json["email"] as String,
    emergencyPhone: json["emergencyPhone"] == null ? null : json["emergencyPhone"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "fullName": fullName,
    if (email != null) "email": email!,
    if (emergencyPhone != null) "emergencyPhone": emergencyPhone!,
  };
    WireValidator.requireValid("UpdateProfile", json);
    return json;
  }
}

