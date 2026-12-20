// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'promotion.dart';
final class PromotionPage {
  const PromotionPage({required this.items, this.nextCursor, this.cityIds});
  final List<Promotion> items;
  final String? nextCursor;
  final List<String>? cityIds;
  factory PromotionPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PromotionPage", json);
    return PromotionPage(
    items: (json["items"] as List<dynamic>).map((e) => Promotion.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
    cityIds: json["cityIds"] == null ? null : (json["cityIds"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
    if (cityIds != null) "cityIds": cityIds!.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("PromotionPage", json);
    return json;
  }
}

