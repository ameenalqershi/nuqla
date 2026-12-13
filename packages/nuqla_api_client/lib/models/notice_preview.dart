// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class NoticePreview {
  const NoticePreview({required this.recipientCount, this.cityId, required this.audience, this.scheduledAt, required this.id, required this.expiresAt});
  final int recipientCount;
  final String? cityId;
  final String audience;
  final DateTime? scheduledAt;
  final String id;
  final DateTime expiresAt;
  factory NoticePreview.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("NoticePreview", json);
    return NoticePreview(
    recipientCount: json["recipientCount"] as int,
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
    audience: json["audience"] as String,
    scheduledAt: json["scheduledAt"] == null ? null : DateTime.parse(json["scheduledAt"] as String),
    id: json["id"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "recipientCount": recipientCount,
    if (cityId != null) "cityId": cityId!,
    "audience": audience,
    if (scheduledAt != null) "scheduledAt": scheduledAt!.toUtc().toIso8601String(),
    "id": id,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("NoticePreview", json);
    return json;
  }
}

