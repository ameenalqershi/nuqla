// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'vehicle_category_count.dart';
final class VehicleFleetSummary {
  const VehicleFleetSummary({required this.categories, required this.expiredDocumentVehicles});
  final List<VehicleCategoryCount> categories;
  final int expiredDocumentVehicles;
  factory VehicleFleetSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleFleetSummary", json);
    return VehicleFleetSummary(
    categories: (json["categories"] as List<dynamic>).map((e) => VehicleCategoryCount.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    expiredDocumentVehicles: json["expiredDocumentVehicles"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "categories": categories.map((e) => e.toJson()).toList(growable: false),
    "expiredDocumentVehicles": expiredDocumentVehicles,
  };
    WireValidator.requireValid("VehicleFleetSummary", json);
    return json;
  }
}

