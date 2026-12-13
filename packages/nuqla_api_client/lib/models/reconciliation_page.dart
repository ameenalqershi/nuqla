// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'reconciliation.dart';
final class ReconciliationPage {
  const ReconciliationPage({required this.items, this.nextCursor});
  final List<Reconciliation> items;
  final String? nextCursor;
  factory ReconciliationPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReconciliationPage", json);
    return ReconciliationPage(
    items: (json["items"] as List<dynamic>).map((e) => Reconciliation.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ReconciliationPage", json);
    return json;
  }
}

