// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'trip.dart';
final class TripPage {
  const TripPage({required this.items, this.nextCursor});
  final List<Trip> items;
  final String? nextCursor;
  factory TripPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripPage", json);
    return TripPage(
    items: (json["items"] as List<dynamic>).map((e) => Trip.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("TripPage", json);
    return json;
  }
}

