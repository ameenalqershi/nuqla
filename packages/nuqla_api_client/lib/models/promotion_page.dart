// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'promotion.dart';
final class PromotionPage {
  const PromotionPage({required this.items, this.nextCursor});
  final List<Promotion> items;
  final String? nextCursor;
  factory PromotionPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PromotionPage", json);
    return PromotionPage(
    items: (json["items"] as List<dynamic>).map((e) => Promotion.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PromotionPage", json);
    return json;
  }
}

