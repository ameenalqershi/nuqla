// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'city.dart';
final class CityPage {
  const CityPage({required this.items, this.nextCursor});
  final List<City> items;
  final String? nextCursor;
  factory CityPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CityPage", json);
    return CityPage(
    items: (json["items"] as List<dynamic>).map((e) => City.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("CityPage", json);
    return json;
  }
}

