// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class StaffRole {
  const StaffRole({required this.id, required this.name, required this.permissions, required this.version, this.description});
  final String id;
  final String name;
  final List<String> permissions;
  final int version;
  final String? description;
  factory StaffRole.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffRole", json);
    return StaffRole(
    id: json["id"] as String,
    name: json["name"] as String,
    permissions: (json["permissions"] as List<dynamic>).map((e) => e as String).toList(growable: false),
    version: json["version"] as int,
    description: json["description"] == null ? null : json["description"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "name": name,
    "permissions": permissions.map((e) => e).toList(growable: false),
    "version": version,
    if (description != null) "description": description!,
  };
    WireValidator.requireValid("StaffRole", json);
    return json;
  }
}

