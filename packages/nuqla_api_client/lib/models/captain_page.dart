// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'captain.dart';
final class CaptainPage {
  const CaptainPage({required this.items, this.nextCursor});
  final List<Captain> items;
  final String? nextCursor;
  factory CaptainPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainPage", json);
    return CaptainPage(
    items: (json["items"] as List<dynamic>).map((e) => Captain.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("CaptainPage", json);
    return json;
  }
}

