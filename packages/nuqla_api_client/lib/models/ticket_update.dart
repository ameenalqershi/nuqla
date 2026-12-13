// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class TicketUpdate {
  const TicketUpdate({required this.status, this.assignedStaffId, this.message, this.attachmentIds});
  final String status;
  final String? assignedStaffId;
  final String? message;
  final List<String>? attachmentIds;
  factory TicketUpdate.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TicketUpdate", json);
    return TicketUpdate(
    status: json["status"] as String,
    assignedStaffId: json["assignedStaffId"] == null ? null : json["assignedStaffId"] as String,
    message: json["message"] == null ? null : json["message"] as String,
    attachmentIds: json["attachmentIds"] == null ? null : (json["attachmentIds"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "status": status,
    if (assignedStaffId != null) "assignedStaffId": assignedStaffId!,
    if (message != null) "message": message!,
    if (attachmentIds != null) "attachmentIds": attachmentIds!.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("TicketUpdate", json);
    return json;
  }
}

