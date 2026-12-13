// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'pricing_rule.dart';
final class PricingRulePage {
  const PricingRulePage({required this.items, this.nextCursor});
  final List<PricingRule> items;
  final String? nextCursor;
  factory PricingRulePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PricingRulePage", json);
    return PricingRulePage(
    items: (json["items"] as List<dynamic>).map((e) => PricingRule.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PricingRulePage", json);
    return json;
  }
}

