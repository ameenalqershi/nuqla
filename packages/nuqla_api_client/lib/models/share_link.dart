// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ShareLink {
  const ShareLink({required this.url, required this.expiresAt});
  final String url;
  final DateTime expiresAt;
  factory ShareLink.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ShareLink", json);
    return ShareLink(
    url: json["url"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "url": url,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ShareLink", json);
    return json;
  }
}

