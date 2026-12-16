// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class StaffInput {
  const StaffInput({required this.name, required this.email, required this.roleId, required this.cityId, this.active, this.resetAccess});
  final String name;
  final String email;
  final String roleId;
  final String cityId;
  final bool? active;
  final bool? resetAccess;
  factory StaffInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffInput", json);
    return StaffInput(
    name: json["name"] as String,
    email: json["email"] as String,
    roleId: json["roleId"] as String,
    cityId: json["cityId"] as String,
    active: json["active"] == null ? null : json["active"] as bool,
    resetAccess: json["resetAccess"] == null ? null : json["resetAccess"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "name": name,
    "email": email,
    "roleId": roleId,
    "cityId": cityId,
    if (active != null) "active": active!,
    if (resetAccess != null) "resetAccess": resetAccess!,
  };
    WireValidator.requireValid("StaffInput", json);
    return json;
  }
}

