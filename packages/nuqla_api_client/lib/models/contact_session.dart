// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ContactSession {
  const ContactSession({required this.contactUri, required this.expiresAt});
  final String contactUri;
  final DateTime expiresAt;
  factory ContactSession.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ContactSession", json);
    return ContactSession(
    contactUri: json["contactUri"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "contactUri": contactUri,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ContactSession", json);
    return json;
  }
}

