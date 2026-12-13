// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'ledger_entry.dart';
final class LedgerEntryPage {
  const LedgerEntryPage({required this.items, this.nextCursor});
  final List<LedgerEntry> items;
  final String? nextCursor;
  factory LedgerEntryPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("LedgerEntryPage", json);
    return LedgerEntryPage(
    items: (json["items"] as List<dynamic>).map((e) => LedgerEntry.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("LedgerEntryPage", json);
    return json;
  }
}

