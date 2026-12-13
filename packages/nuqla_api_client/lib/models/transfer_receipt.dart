// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class TransferReceipt {
  const TransferReceipt({required this.id, required this.amount, required this.status, required this.createdAt});
  final String id;
  final Money amount;
  final String status;
  final DateTime createdAt;
  factory TransferReceipt.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TransferReceipt", json);
    return TransferReceipt(
    id: json["id"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    status: json["status"] as String,
    createdAt: DateTime.parse(json["createdAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "amount": amount.toJson(),
    "status": status,
    "createdAt": createdAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("TransferReceipt", json);
    return json;
  }
}

