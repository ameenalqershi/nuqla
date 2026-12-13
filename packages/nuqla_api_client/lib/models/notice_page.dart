// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'notice.dart';
final class NoticePage {
  const NoticePage({required this.items, this.nextCursor});
  final List<Notice> items;
  final String? nextCursor;
  factory NoticePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("NoticePage", json);
    return NoticePage(
    items: (json["items"] as List<dynamic>).map((e) => Notice.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("NoticePage", json);
    return json;
  }
}

