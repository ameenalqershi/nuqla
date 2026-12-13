// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class NoticeInput {
  const NoticeInput({required this.title, required this.body, required this.audience, this.cityId, this.scheduledAt});
  final String title;
  final String body;
  final String audience;
  final String? cityId;
  final DateTime? scheduledAt;
  factory NoticeInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("NoticeInput", json);
    return NoticeInput(
    title: json["title"] as String,
    body: json["body"] as String,
    audience: json["audience"] as String,
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
    scheduledAt: json["scheduledAt"] == null ? null : DateTime.parse(json["scheduledAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "title": title,
    "body": body,
    "audience": audience,
    if (cityId != null) "cityId": cityId!,
    if (scheduledAt != null) "scheduledAt": scheduledAt!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("NoticeInput", json);
    return json;
  }
}

