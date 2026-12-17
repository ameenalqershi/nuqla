// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class Withdrawal {
  const Withdrawal({required this.id, required this.amount, required this.status, this.reasonCode, required this.version, required this.referenceNumber, this.captainName, this.providerName, this.maskedAccount, this.createdAt});
  final String id;
  final Money amount;
  final String status;
  final String? reasonCode;
  final int version;
  final String referenceNumber;
  final String? captainName;
  final String? providerName;
  final String? maskedAccount;
  final DateTime? createdAt;
  factory Withdrawal.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Withdrawal", json);
    return Withdrawal(
    id: json["id"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    status: json["status"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    version: json["version"] as int,
    referenceNumber: json["referenceNumber"] as String,
    captainName: json["captainName"] == null ? null : json["captainName"] as String,
    providerName: json["providerName"] == null ? null : json["providerName"] as String,
    maskedAccount: json["maskedAccount"] == null ? null : json["maskedAccount"] as String,
    createdAt: json["createdAt"] == null ? null : DateTime.parse(json["createdAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "amount": amount.toJson(),
    "status": status,
    if (reasonCode != null) "reasonCode": reasonCode!,
    "version": version,
    "referenceNumber": referenceNumber,
    if (captainName != null) "captainName": captainName!,
    if (providerName != null) "providerName": providerName!,
    if (maskedAccount != null) "maskedAccount": maskedAccount!,
    if (createdAt != null) "createdAt": createdAt!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("Withdrawal", json);
    return json;
  }
}

