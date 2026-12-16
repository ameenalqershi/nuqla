// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Staff {
  const Staff({required this.id, required this.name, required this.username, required this.permissions, required this.active, required this.version, this.email, this.roleId, this.cityId, this.activationCode, this.activationExpiresAt});
  final String id;
  final String name;
  final String username;
  final List<String> permissions;
  final bool active;
  final int version;
  final String? email;
  final String? roleId;
  final String? cityId;
  final String? activationCode;
  final DateTime? activationExpiresAt;
  factory Staff.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Staff", json);
    return Staff(
    id: json["id"] as String,
    name: json["name"] as String,
    username: json["username"] as String,
    permissions: (json["permissions"] as List<dynamic>).map((e) => e as String).toList(growable: false),
    active: json["active"] as bool,
    version: json["version"] as int,
    email: json["email"] == null ? null : json["email"] as String,
    roleId: json["roleId"] == null ? null : json["roleId"] as String,
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
    activationCode: json["activationCode"] == null ? null : json["activationCode"] as String,
    activationExpiresAt: json["activationExpiresAt"] == null ? null : DateTime.parse(json["activationExpiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "name": name,
    "username": username,
    "permissions": permissions.map((e) => e).toList(growable: false),
    "active": active,
    "version": version,
    if (email != null) "email": email!,
    if (roleId != null) "roleId": roleId!,
    if (cityId != null) "cityId": cityId!,
    if (activationCode != null) "activationCode": activationCode!,
    if (activationExpiresAt != null) "activationExpiresAt": activationExpiresAt!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("Staff", json);
    return json;
  }
}

