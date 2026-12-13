// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class StaffRoleInput {
  const StaffRoleInput({required this.name, required this.permissions});
  final String name;
  final List<String> permissions;
  factory StaffRoleInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffRoleInput", json);
    return StaffRoleInput(
    name: json["name"] as String,
    permissions: (json["permissions"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "name": name,
    "permissions": permissions.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("StaffRoleInput", json);
    return json;
  }
}

