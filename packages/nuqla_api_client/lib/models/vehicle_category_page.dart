// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'vehicle_category.dart';
final class VehicleCategoryPage {
  const VehicleCategoryPage({required this.items, this.nextCursor});
  final List<VehicleCategory> items;
  final String? nextCursor;
  factory VehicleCategoryPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleCategoryPage", json);
    return VehicleCategoryPage(
    items: (json["items"] as List<dynamic>).map((e) => VehicleCategory.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("VehicleCategoryPage", json);
    return json;
  }
}

