// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class MessageInput {
  const MessageInput({required this.body, this.attachmentIds});
  final String body;
  final List<String>? attachmentIds;
  factory MessageInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("MessageInput", json);
    return MessageInput(
    body: json["body"] as String,
    attachmentIds: json["attachmentIds"] == null ? null : (json["attachmentIds"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "body": body,
    if (attachmentIds != null) "attachmentIds": attachmentIds!.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("MessageInput", json);
    return json;
  }
}

