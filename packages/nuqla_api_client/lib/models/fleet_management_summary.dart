// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class FleetManagementSummary {
  const FleetManagementSummary({required this.availableCaptains, required this.pendingCaptains, required this.suspendedCaptains, this.averageRating, required this.expiredDocumentVehicles});
  final int availableCaptains;
  final int pendingCaptains;
  final int suspendedCaptains;
  final double? averageRating;
  final int expiredDocumentVehicles;
  factory FleetManagementSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FleetManagementSummary", json);
    return FleetManagementSummary(
    availableCaptains: json["availableCaptains"] as int,
    pendingCaptains: json["pendingCaptains"] as int,
    suspendedCaptains: json["suspendedCaptains"] as int,
    averageRating: json["averageRating"] == null ? null : (json["averageRating"] as num).toDouble(),
    expiredDocumentVehicles: json["expiredDocumentVehicles"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "availableCaptains": availableCaptains,
    "pendingCaptains": pendingCaptains,
    "suspendedCaptains": suspendedCaptains,
    if (averageRating != null) "averageRating": averageRating!,
    "expiredDocumentVehicles": expiredDocumentVehicles,
  };
    WireValidator.requireValid("FleetManagementSummary", json);
    return json;
  }
}

