// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class IncidentInput {
  const IncidentInput({this.tripId, required this.category, required this.description, this.location, this.attachmentIds});
  final String? tripId;
  final String category;
  final String description;
  final GeoPoint? location;
  final List<String>? attachmentIds;
  factory IncidentInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("IncidentInput", json);
    return IncidentInput(
    tripId: json["tripId"] == null ? null : json["tripId"] as String,
    category: json["category"] as String,
    description: json["description"] as String,
    location: json["location"] == null ? null : GeoPoint.fromJson(json["location"] as Map<String, dynamic>),
    attachmentIds: json["attachmentIds"] == null ? null : (json["attachmentIds"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    if (tripId != null) "tripId": tripId!,
    "category": category,
    "description": description,
    if (location != null) "location": location!.toJson(),
    if (attachmentIds != null) "attachmentIds": attachmentIds!.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("IncidentInput", json);
    return json;
  }
}

