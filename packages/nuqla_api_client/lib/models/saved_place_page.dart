// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'saved_place.dart';
final class SavedPlacePage {
  const SavedPlacePage({required this.items, this.nextCursor});
  final List<SavedPlace> items;
  final String? nextCursor;
  factory SavedPlacePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SavedPlacePage", json);
    return SavedPlacePage(
    items: (json["items"] as List<dynamic>).map((e) => SavedPlace.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("SavedPlacePage", json);
    return json;
  }
}

