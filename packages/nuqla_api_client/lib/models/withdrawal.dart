// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class Withdrawal {
  const Withdrawal({required this.id, required this.amount, required this.status, this.reasonCode, required this.version, required this.referenceNumber});
  final String id;
  final Money amount;
  final String status;
  final String? reasonCode;
  final int version;
  final String referenceNumber;
  factory Withdrawal.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Withdrawal", json);
    return Withdrawal(
    id: json["id"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    status: json["status"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    version: json["version"] as int,
    referenceNumber: json["referenceNumber"] as String,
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
  };
    WireValidator.requireValid("Withdrawal", json);
    return json;
  }
}

