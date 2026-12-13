// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'dispatch_rule.dart';
final class DispatchRulePage {
  const DispatchRulePage({required this.items, this.nextCursor});
  final List<DispatchRule> items;
  final String? nextCursor;
  factory DispatchRulePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DispatchRulePage", json);
    return DispatchRulePage(
    items: (json["items"] as List<dynamic>).map((e) => DispatchRule.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("DispatchRulePage", json);
    return json;
  }
}

