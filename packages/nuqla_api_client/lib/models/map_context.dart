// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class MapContext {
  const MapContext({required this.cityId, required this.cityName, this.streetName, this.districtName, required this.point});
  final String cityId;
  final String cityName;
  final String? streetName;
  final String? districtName;
  final GeoPoint point;
  factory MapContext.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("MapContext", json);
    return MapContext(
    cityId: json["cityId"] as String,
    cityName: json["cityName"] as String,
    streetName: json["streetName"] == null ? null : json["streetName"] as String,
    districtName: json["districtName"] == null ? null : json["districtName"] as String,
    point: GeoPoint.fromJson(json["point"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "cityId": cityId,
    "cityName": cityName,
    if (streetName != null) "streetName": streetName!,
    if (districtName != null) "districtName": districtName!,
    "point": point.toJson(),
  };
    WireValidator.requireValid("MapContext", json);
    return json;
  }
}

