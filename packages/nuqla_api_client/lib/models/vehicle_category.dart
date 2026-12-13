// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class VehicleCategory {
  const VehicleCategory({required this.id, required this.name, required this.seats, required this.enabled, required this.version, this.vehicleRequirements});
  final String id;
  final String name;
  final int seats;
  final bool enabled;
  final int version;
  final String? vehicleRequirements;
  factory VehicleCategory.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleCategory", json);
    return VehicleCategory(
    id: json["id"] as String,
    name: json["name"] as String,
    seats: json["seats"] as int,
    enabled: json["enabled"] as bool,
    version: json["version"] as int,
    vehicleRequirements: json["vehicleRequirements"] == null ? null : json["vehicleRequirements"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "name": name,
    "seats": seats,
    "enabled": enabled,
    "version": version,
    if (vehicleRequirements != null) "vehicleRequirements": vehicleRequirements!,
  };
    WireValidator.requireValid("VehicleCategory", json);
    return json;
  }
}

