// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'live_event.dart';
final class LiveEventPage {
  const LiveEventPage({required this.items, this.nextCursor});
  final List<LiveEvent> items;
  final String? nextCursor;
  factory LiveEventPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("LiveEventPage", json);
    return LiveEventPage(
    items: (json["items"] as List<dynamic>).map((e) => LiveEvent.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("LiveEventPage", json);
    return json;
  }
}

