// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class TripParty {
  const TripParty({required this.id, required this.displayName, this.rating});
  final String id;
  final String displayName;
  final double? rating;
  factory TripParty.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripParty", json);
    return TripParty(
    id: json["id"] as String,
    displayName: json["displayName"] as String,
    rating: json["rating"] == null ? null : (json["rating"] as num).toDouble(),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "displayName": displayName,
    if (rating != null) "rating": rating!,
  };
    WireValidator.requireValid("TripParty", json);
    return json;
  }
}

