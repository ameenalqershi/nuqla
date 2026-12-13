// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class VehicleCategoryInput {
  const VehicleCategoryInput({required this.name, required this.seats, required this.enabled, this.vehicleRequirements});
  final String name;
  final int seats;
  final bool enabled;
  final String? vehicleRequirements;
  factory VehicleCategoryInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleCategoryInput", json);
    return VehicleCategoryInput(
    name: json["name"] as String,
    seats: json["seats"] as int,
    enabled: json["enabled"] as bool,
    vehicleRequirements: json["vehicleRequirements"] == null ? null : json["vehicleRequirements"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "name": name,
    "seats": seats,
    "enabled": enabled,
    if (vehicleRequirements != null) "vehicleRequirements": vehicleRequirements!,
  };
    WireValidator.requireValid("VehicleCategoryInput", json);
    return json;
  }
}

