// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class Approval {
  const Approval({required this.id, required this.actionType, required this.resourceId, required this.requesterId, required this.status, required this.version, this.referenceNumber, this.amount, required this.commandDigest, required this.expiresAt, required this.resourceVersion});
  final String id;
  final String actionType;
  final String resourceId;
  final String requesterId;
  final String status;
  final int version;
  final String? referenceNumber;
  final Money? amount;
  final String commandDigest;
  final DateTime expiresAt;
  final int resourceVersion;
  factory Approval.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Approval", json);
    return Approval(
    id: json["id"] as String,
    actionType: json["actionType"] as String,
    resourceId: json["resourceId"] as String,
    requesterId: json["requesterId"] as String,
    status: json["status"] as String,
    version: json["version"] as int,
    referenceNumber: json["referenceNumber"] == null ? null : json["referenceNumber"] as String,
    amount: json["amount"] == null ? null : Money.fromJson(json["amount"] as Map<String, dynamic>),
    commandDigest: json["commandDigest"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    resourceVersion: json["resourceVersion"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "actionType": actionType,
    "resourceId": resourceId,
    "requesterId": requesterId,
    "status": status,
    "version": version,
    if (referenceNumber != null) "referenceNumber": referenceNumber!,
    if (amount != null) "amount": amount!.toJson(),
    "commandDigest": commandDigest,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "resourceVersion": resourceVersion,
  };
    WireValidator.requireValid("Approval", json);
    return json;
  }
}

