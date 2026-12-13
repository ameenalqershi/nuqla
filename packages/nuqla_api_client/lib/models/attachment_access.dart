// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class AttachmentAccess {
  const AttachmentAccess({required this.url, required this.expiresAt});
  final String url;
  final DateTime expiresAt;
  factory AttachmentAccess.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AttachmentAccess", json);
    return AttachmentAccess(
    url: json["url"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "url": url,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("AttachmentAccess", json);
    return json;
  }
}

