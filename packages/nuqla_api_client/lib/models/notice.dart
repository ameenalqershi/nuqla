// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Notice {
  const Notice({required this.id, required this.title, required this.body, required this.kind, this.readAt, required this.createdAt, this.resourceId, this.resourceKind});
  final String id;
  final String title;
  final String body;
  final String kind;
  final DateTime? readAt;
  final DateTime createdAt;
  final String? resourceId;
  final String? resourceKind;
  factory Notice.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Notice", json);
    return Notice(
    id: json["id"] as String,
    title: json["title"] as String,
    body: json["body"] as String,
    kind: json["kind"] as String,
    readAt: json["readAt"] == null ? null : DateTime.parse(json["readAt"] as String),
    createdAt: DateTime.parse(json["createdAt"] as String),
    resourceId: json["resourceId"] == null ? null : json["resourceId"] as String,
    resourceKind: json["resourceKind"] == null ? null : json["resourceKind"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "title": title,
    "body": body,
    "kind": kind,
    if (readAt != null) "readAt": readAt!.toUtc().toIso8601String(),
    "createdAt": createdAt.toUtc().toIso8601String(),
    if (resourceId != null) "resourceId": resourceId!,
    if (resourceKind != null) "resourceKind": resourceKind!,
  };
    WireValidator.requireValid("Notice", json);
    return json;
  }
}

