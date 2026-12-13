// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class TransferQuoteRequest {
  const TransferQuoteRequest({required this.recipientPhone, required this.amount, this.notes});
  final String recipientPhone;
  final Money amount;
  final String? notes;
  factory TransferQuoteRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TransferQuoteRequest", json);
    return TransferQuoteRequest(
    recipientPhone: json["recipientPhone"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "recipientPhone": recipientPhone,
    "amount": amount.toJson(),
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("TransferQuoteRequest", json);
    return json;
  }
}

