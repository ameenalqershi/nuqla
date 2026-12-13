// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'expense.dart';
final class ExpensePage {
  const ExpensePage({required this.items, this.nextCursor});
  final List<Expense> items;
  final String? nextCursor;
  factory ExpensePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ExpensePage", json);
    return ExpensePage(
    items: (json["items"] as List<dynamic>).map((e) => Expense.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ExpensePage", json);
    return json;
  }
}

