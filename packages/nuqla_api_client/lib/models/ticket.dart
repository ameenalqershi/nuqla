// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'ticket_message.dart';
final class Ticket {
  const Ticket({required this.id, required this.subject, required this.status, required this.category, required this.messages, required this.version, required this.referenceNumber, this.assignedStaffId, this.tripId, this.priority, required this.createdAt, this.requesterDisplayName, this.assignedStaffName, this.tripReference});
  final String id;
  final String subject;
  final String status;
  final String category;
  final List<TicketMessage> messages;
  final int version;
  final String referenceNumber;
  final String? assignedStaffId;
  final String? tripId;
  final String? priority;
  final DateTime createdAt;
  final String? requesterDisplayName;
  final String? assignedStaffName;
  final String? tripReference;
  factory Ticket.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Ticket", json);
    return Ticket(
    id: json["id"] as String,
    subject: json["subject"] as String,
    status: json["status"] as String,
    category: json["category"] as String,
    messages: (json["messages"] as List<dynamic>).map((e) => TicketMessage.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    version: json["version"] as int,
    referenceNumber: json["referenceNumber"] as String,
    assignedStaffId: json["assignedStaffId"] == null ? null : json["assignedStaffId"] as String,
    tripId: json["tripId"] == null ? null : json["tripId"] as String,
    priority: json["priority"] == null ? null : json["priority"] as String,
    createdAt: DateTime.parse(json["createdAt"] as String),
    requesterDisplayName: json["requesterDisplayName"] == null ? null : json["requesterDisplayName"] as String,
    assignedStaffName: json["assignedStaffName"] == null ? null : json["assignedStaffName"] as String,
    tripReference: json["tripReference"] == null ? null : json["tripReference"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "subject": subject,
    "status": status,
    "category": category,
    "messages": messages.map((e) => e.toJson()).toList(growable: false),
    "version": version,
    "referenceNumber": referenceNumber,
    if (assignedStaffId != null) "assignedStaffId": assignedStaffId!,
    if (tripId != null) "tripId": tripId!,
    if (priority != null) "priority": priority!,
    "createdAt": createdAt.toUtc().toIso8601String(),
    if (requesterDisplayName != null) "requesterDisplayName": requesterDisplayName!,
    if (assignedStaffName != null) "assignedStaffName": assignedStaffName!,
    if (tripReference != null) "tripReference": tripReference!,
  };
    WireValidator.requireValid("Ticket", json);
    return json;
  }
}

