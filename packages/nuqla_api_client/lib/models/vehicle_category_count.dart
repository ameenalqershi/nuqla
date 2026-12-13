// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class VehicleCategoryCount {
  const VehicleCategoryCount({required this.categoryId, required this.categoryName, required this.vehicleCount});
  final String categoryId;
  final String categoryName;
  final int vehicleCount;
  factory VehicleCategoryCount.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleCategoryCount", json);
    return VehicleCategoryCount(
    categoryId: json["categoryId"] as String,
    categoryName: json["categoryName"] as String,
    vehicleCount: json["vehicleCount"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "categoryId": categoryId,
    "categoryName": categoryName,
    "vehicleCount": vehicleCount,
  };
    WireValidator.requireValid("VehicleCategoryCount", json);
    return json;
  }
}

