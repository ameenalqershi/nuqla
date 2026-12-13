// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Session {
  const Session({required this.accessToken, required this.refreshToken, required this.expiresAt, required this.actorId, required this.role, required this.permissions});
  final String accessToken;
  final String refreshToken;
  final DateTime expiresAt;
  final String actorId;
  final String role;
  final List<String> permissions;
  factory Session.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Session", json);
    return Session(
    accessToken: json["accessToken"] as String,
    refreshToken: json["refreshToken"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    actorId: json["actorId"] as String,
    role: json["role"] as String,
    permissions: (json["permissions"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "accessToken": accessToken,
    "refreshToken": refreshToken,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "actorId": actorId,
    "role": role,
    "permissions": permissions.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("Session", json);
    return json;
  }
}

