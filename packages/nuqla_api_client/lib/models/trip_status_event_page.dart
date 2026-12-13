// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'trip_status_event.dart';
final class TripStatusEventPage {
  const TripStatusEventPage({required this.items, this.nextCursor});
  final List<TripStatusEvent> items;
  final String? nextCursor;
  factory TripStatusEventPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripStatusEventPage", json);
    return TripStatusEventPage(
    items: (json["items"] as List<dynamic>).map((e) => TripStatusEvent.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("TripStatusEventPage", json);
    return json;
  }
}

