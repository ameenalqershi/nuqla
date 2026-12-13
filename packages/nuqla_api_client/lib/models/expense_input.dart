// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class ExpenseInput {
  const ExpenseInput({required this.amount, required this.category, required this.incurredAt, this.notes});
  final Money amount;
  final String category;
  final DateTime incurredAt;
  final String? notes;
  factory ExpenseInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ExpenseInput", json);
    return ExpenseInput(
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    category: json["category"] as String,
    incurredAt: DateTime.parse(json["incurredAt"] as String),
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "amount": amount.toJson(),
    "category": category,
    "incurredAt": incurredAt.toUtc().toIso8601String(),
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("ExpenseInput", json);
    return json;
  }
}

