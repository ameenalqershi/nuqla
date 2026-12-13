// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'settlement.dart';
final class SettlementPage {
  const SettlementPage({required this.items, this.nextCursor});
  final List<Settlement> items;
  final String? nextCursor;
  factory SettlementPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SettlementPage", json);
    return SettlementPage(
    items: (json["items"] as List<dynamic>).map((e) => Settlement.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("SettlementPage", json);
    return json;
  }
}

