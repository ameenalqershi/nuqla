// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Incident {
  const Incident({required this.id, this.tripId, required this.status, required this.category, required this.createdAt, required this.version, required this.referenceNumber, this.assignedStaffId, required this.updatedAt, this.tripReference, this.assignedStaffName});
  final String id;
  final String? tripId;
  final String status;
  final String category;
  final DateTime createdAt;
  final int version;
  final String referenceNumber;
  final String? assignedStaffId;
  final DateTime updatedAt;
  final String? tripReference;
  final String? assignedStaffName;
  factory Incident.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Incident", json);
    return Incident(
    id: json["id"] as String,
    tripId: json["tripId"] == null ? null : json["tripId"] as String,
    status: json["status"] as String,
    category: json["category"] as String,
    createdAt: DateTime.parse(json["createdAt"] as String),
    version: json["version"] as int,
    referenceNumber: json["referenceNumber"] as String,
    assignedStaffId: json["assignedStaffId"] == null ? null : json["assignedStaffId"] as String,
    updatedAt: DateTime.parse(json["updatedAt"] as String),
    tripReference: json["tripReference"] == null ? null : json["tripReference"] as String,
    assignedStaffName: json["assignedStaffName"] == null ? null : json["assignedStaffName"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    if (tripId != null) "tripId": tripId!,
    "status": status,
    "category": category,
    "createdAt": createdAt.toUtc().toIso8601String(),
    "version": version,
    "referenceNumber": referenceNumber,
    if (assignedStaffId != null) "assignedStaffId": assignedStaffId!,
    "updatedAt": updatedAt.toUtc().toIso8601String(),
    if (tripReference != null) "tripReference": tripReference!,
    if (assignedStaffName != null) "assignedStaffName": assignedStaffName!,
  };
    WireValidator.requireValid("Incident", json);
    return json;
  }
}

