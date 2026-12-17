// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class Refund {
  const Refund({required this.id, required this.paymentId, required this.amount, required this.status, required this.version, required this.referenceNumber, required this.reasonCode, this.tripId, this.refundMethod, this.requesterId, this.createdAt});
  final String id;
  final String paymentId;
  final Money amount;
  final String status;
  final int version;
  final String referenceNumber;
  final String reasonCode;
  final String? tripId;
  final String? refundMethod;
  final String? requesterId;
  final DateTime? createdAt;
  factory Refund.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Refund", json);
    return Refund(
    id: json["id"] as String,
    paymentId: json["paymentId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    status: json["status"] as String,
    version: json["version"] as int,
    referenceNumber: json["referenceNumber"] as String,
    reasonCode: json["reasonCode"] as String,
    tripId: json["tripId"] == null ? null : json["tripId"] as String,
    refundMethod: json["refundMethod"] == null ? null : json["refundMethod"] as String,
    requesterId: json["requesterId"] == null ? null : json["requesterId"] as String,
    createdAt: json["createdAt"] == null ? null : DateTime.parse(json["createdAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "paymentId": paymentId,
    "amount": amount.toJson(),
    "status": status,
    "version": version,
    "referenceNumber": referenceNumber,
    "reasonCode": reasonCode,
    if (tripId != null) "tripId": tripId!,
    if (refundMethod != null) "refundMethod": refundMethod!,
    if (requesterId != null) "requesterId": requesterId!,
    if (createdAt != null) "createdAt": createdAt!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("Refund", json);
    return json;
  }
}

