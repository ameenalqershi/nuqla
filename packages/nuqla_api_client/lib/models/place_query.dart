// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class PlaceQuery {
  const PlaceQuery({required this.query, this.near});
  final String query;
  final GeoPoint? near;
  factory PlaceQuery.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PlaceQuery", json);
    return PlaceQuery(
    query: json["query"] as String,
    near: json["near"] == null ? null : GeoPoint.fromJson(json["near"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "query": query,
    if (near != null) "near": near!.toJson(),
  };
    WireValidator.requireValid("PlaceQuery", json);
    return json;
  }
}

