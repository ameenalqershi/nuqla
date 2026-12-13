// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class DeletionReceipt {
  const DeletionReceipt({required this.requestId, required this.status, required this.requestedAt});
  final String requestId;
  final String status;
  final DateTime requestedAt;
  factory DeletionReceipt.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DeletionReceipt", json);
    return DeletionReceipt(
    requestId: json["requestId"] as String,
    status: json["status"] as String,
    requestedAt: DateTime.parse(json["requestedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "requestId": requestId,
    "status": status,
    "requestedAt": requestedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("DeletionReceipt", json);
    return json;
  }
}

