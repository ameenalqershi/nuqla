// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'attachment.dart';
final class TicketMessage {
  const TicketMessage({required this.id, required this.senderId, required this.body, required this.createdAt, this.attachments});
  final String id;
  final String senderId;
  final String body;
  final DateTime createdAt;
  final List<Attachment>? attachments;
  factory TicketMessage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TicketMessage", json);
    return TicketMessage(
    id: json["id"] as String,
    senderId: json["senderId"] as String,
    body: json["body"] as String,
    createdAt: DateTime.parse(json["createdAt"] as String),
    attachments: json["attachments"] == null ? null : (json["attachments"] as List<dynamic>).map((e) => Attachment.fromJson(e as Map<String, dynamic>)).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "senderId": senderId,
    "body": body,
    "createdAt": createdAt.toUtc().toIso8601String(),
    if (attachments != null) "attachments": attachments!.map((e) => e.toJson()).toList(growable: false),
  };
    WireValidator.requireValid("TicketMessage", json);
    return json;
  }
}

