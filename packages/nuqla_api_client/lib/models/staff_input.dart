// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class StaffInput {
  const StaffInput({required this.name, required this.email, required this.roleId, required this.cityId});
  final String name;
  final String email;
  final String roleId;
  final String cityId;
  factory StaffInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffInput", json);
    return StaffInput(
    name: json["name"] as String,
    email: json["email"] as String,
    roleId: json["roleId"] as String,
    cityId: json["cityId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "name": name,
    "email": email,
    "roleId": roleId,
    "cityId": cityId,
  };
    WireValidator.requireValid("StaffInput", json);
    return json;
  }
}

