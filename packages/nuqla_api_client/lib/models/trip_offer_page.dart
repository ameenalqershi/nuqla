// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'trip_offer.dart';
final class TripOfferPage {
  const TripOfferPage({required this.items, this.nextCursor});
  final List<TripOffer> items;
  final String? nextCursor;
  factory TripOfferPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripOfferPage", json);
    return TripOfferPage(
    items: (json["items"] as List<dynamic>).map((e) => TripOffer.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("TripOfferPage", json);
    return json;
  }
}

