// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class TopUpQuote {
  const TopUpQuote({required this.id, required this.amount, required this.fee, required this.total, required this.expiresAt});
  final String id;
  final Money amount;
  final Money fee;
  final Money total;
  final DateTime expiresAt;
  factory TopUpQuote.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TopUpQuote", json);
    return TopUpQuote(
    id: json["id"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    fee: Money.fromJson(json["fee"] as Map<String, dynamic>),
    total: Money.fromJson(json["total"] as Map<String, dynamic>),
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "amount": amount.toJson(),
    "fee": fee.toJson(),
    "total": total.toJson(),
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("TopUpQuote", json);
    return json;
  }
}

