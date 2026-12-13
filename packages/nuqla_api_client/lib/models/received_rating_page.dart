// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'received_rating.dart';
final class ReceivedRatingPage {
  const ReceivedRatingPage({required this.items, this.nextCursor});
  final List<ReceivedRating> items;
  final String? nextCursor;
  factory ReceivedRatingPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReceivedRatingPage", json);
    return ReceivedRatingPage(
    items: (json["items"] as List<dynamic>).map((e) => ReceivedRating.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ReceivedRatingPage", json);
    return json;
  }
}

