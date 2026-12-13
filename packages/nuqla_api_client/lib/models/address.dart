// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'geo_point.dart';
final class Address {
  const Address({required this.id, required this.label, required this.formattedAddress, required this.point});
  final String id;
  final String label;
  final String formattedAddress;
  final GeoPoint point;
  factory Address.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Address", json);
    return Address(
    id: json["id"] as String,
    label: json["label"] as String,
    formattedAddress: json["formattedAddress"] as String,
    point: GeoPoint.fromJson(json["point"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "label": label,
    "formattedAddress": formattedAddress,
    "point": point.toJson(),
  };
    WireValidator.requireValid("Address", json);
    return json;
  }
}

