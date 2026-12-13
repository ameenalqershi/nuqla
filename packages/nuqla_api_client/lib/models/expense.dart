// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class Expense {
  const Expense({required this.id, required this.amount, required this.category, required this.incurredAt, this.notes});
  final String id;
  final Money amount;
  final String category;
  final DateTime incurredAt;
  final String? notes;
  factory Expense.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Expense", json);
    return Expense(
    id: json["id"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    category: json["category"] as String,
    incurredAt: DateTime.parse(json["incurredAt"] as String),
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "amount": amount.toJson(),
    "category": category,
    "incurredAt": incurredAt.toUtc().toIso8601String(),
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("Expense", json);
    return json;
  }
}

