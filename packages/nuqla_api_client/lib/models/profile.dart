// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Profile {
  const Profile({required this.id, required this.fullName, required this.phone, this.email, this.emergencyPhone, required this.status, required this.version, this.cityId});
  final String id;
  final String fullName;
  final String phone;
  final String? email;
  final String? emergencyPhone;
  final String status;
  final int version;
  final String? cityId;
  factory Profile.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Profile", json);
    return Profile(
    id: json["id"] as String,
    fullName: json["fullName"] as String,
    phone: json["phone"] as String,
    email: json["email"] == null ? null : json["email"] as String,
    emergencyPhone: json["emergencyPhone"] == null ? null : json["emergencyPhone"] as String,
    status: json["status"] as String,
    version: json["version"] as int,
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "fullName": fullName,
    "phone": phone,
    if (email != null) "email": email!,
    if (emergencyPhone != null) "emergencyPhone": emergencyPhone!,
    "status": status,
    "version": version,
    if (cityId != null) "cityId": cityId!,
  };
    WireValidator.requireValid("Profile", json);
    return json;
  }
}

