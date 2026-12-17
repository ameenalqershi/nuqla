// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'category_proposal.dart';
final class VehicleCategory {
  const VehicleCategory({required this.id, required this.name, required this.seats, required this.enabled, required this.version, this.vehicleRequirements, this.pendingChange});
  final String id;
  final String name;
  final int seats;
  final bool enabled;
  final int version;
  final String? vehicleRequirements;
  final CategoryProposal? pendingChange;
  factory VehicleCategory.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleCategory", json);
    return VehicleCategory(
    id: json["id"] as String,
    name: json["name"] as String,
    seats: json["seats"] as int,
    enabled: json["enabled"] as bool,
    version: json["version"] as int,
    vehicleRequirements: json["vehicleRequirements"] == null ? null : json["vehicleRequirements"] as String,
    pendingChange: json["pendingChange"] == null ? null : CategoryProposal.fromJson(json["pendingChange"] as Map<String, dynamic>),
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
    if (pendingChange != null) "pendingChange": pendingChange!.toJson(),
  };
    WireValidator.requireValid("VehicleCategory", json);
    return json;
  }
}

