// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'vehicle_category_input.dart';
final class CategoryProposal {
  const CategoryProposal({required this.id, required this.requesterId, this.requesterName, required this.input, required this.expiresAt, required this.vehiclesToReview});
  final String id;
  final String requesterId;
  final String? requesterName;
  final VehicleCategoryInput input;
  final DateTime expiresAt;
  final int vehiclesToReview;
  factory CategoryProposal.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CategoryProposal", json);
    return CategoryProposal(
    id: json["id"] as String,
    requesterId: json["requesterId"] as String,
    requesterName: json["requesterName"] == null ? null : json["requesterName"] as String,
    input: VehicleCategoryInput.fromJson(json["input"] as Map<String, dynamic>),
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    vehiclesToReview: json["vehiclesToReview"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "requesterId": requesterId,
    if (requesterName != null) "requesterName": requesterName!,
    "input": input.toJson(),
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "vehiclesToReview": vehiclesToReview,
  };
    WireValidator.requireValid("CategoryProposal", json);
    return json;
  }
}

