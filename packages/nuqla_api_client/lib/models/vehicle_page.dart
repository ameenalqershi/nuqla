// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'vehicle.dart';
final class VehiclePage {
  const VehiclePage({required this.items, this.nextCursor});
  final List<Vehicle> items;
  final String? nextCursor;
  factory VehiclePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehiclePage", json);
    return VehiclePage(
    items: (json["items"] as List<dynamic>).map((e) => Vehicle.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("VehiclePage", json);
    return json;
  }
}

