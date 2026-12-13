// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class TransferQuote {
  const TransferQuote({required this.id, required this.recipientDisplayName, required this.maskedRecipient, required this.amount, required this.fee, required this.total, required this.expiresAt});
  final String id;
  final String recipientDisplayName;
  final String maskedRecipient;
  final Money amount;
  final Money fee;
  final Money total;
  final DateTime expiresAt;
  factory TransferQuote.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TransferQuote", json);
    return TransferQuote(
    id: json["id"] as String,
    recipientDisplayName: json["recipientDisplayName"] as String,
    maskedRecipient: json["maskedRecipient"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    fee: Money.fromJson(json["fee"] as Map<String, dynamic>),
    total: Money.fromJson(json["total"] as Map<String, dynamic>),
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "recipientDisplayName": recipientDisplayName,
    "maskedRecipient": maskedRecipient,
    "amount": amount.toJson(),
    "fee": fee.toJson(),
    "total": total.toJson(),
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("TransferQuote", json);
    return json;
  }
}

