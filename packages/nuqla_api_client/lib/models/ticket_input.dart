// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class TicketInput {
  const TicketInput({required this.subject, required this.category, required this.message, this.tripId, this.attachmentIds});
  final String subject;
  final String category;
  final String message;
  final String? tripId;
  final List<String>? attachmentIds;
  factory TicketInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TicketInput", json);
    return TicketInput(
    subject: json["subject"] as String,
    category: json["category"] as String,
    message: json["message"] as String,
    tripId: json["tripId"] == null ? null : json["tripId"] as String,
    attachmentIds: json["attachmentIds"] == null ? null : (json["attachmentIds"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "subject": subject,
    "category": category,
    "message": message,
    if (tripId != null) "tripId": tripId!,
    if (attachmentIds != null) "attachmentIds": attachmentIds!.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("TicketInput", json);
    return json;
  }
}

