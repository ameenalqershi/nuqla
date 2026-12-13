// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'captain_location.dart';
final class CaptainLocationPage {
  const CaptainLocationPage({required this.items, this.nextCursor});
  final List<CaptainLocation> items;
  final String? nextCursor;
  factory CaptainLocationPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainLocationPage", json);
    return CaptainLocationPage(
    items: (json["items"] as List<dynamic>).map((e) => CaptainLocation.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("CaptainLocationPage", json);
    return json;
  }
}

