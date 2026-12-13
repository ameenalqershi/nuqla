// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'zone.dart';
final class ZonePage {
  const ZonePage({required this.items, this.nextCursor});
  final List<Zone> items;
  final String? nextCursor;
  factory ZonePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZonePage", json);
    return ZonePage(
    items: (json["items"] as List<dynamic>).map((e) => Zone.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ZonePage", json);
    return json;
  }
}

