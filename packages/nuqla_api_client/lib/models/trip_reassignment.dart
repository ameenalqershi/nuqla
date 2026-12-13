// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class TripReassignment {
  const TripReassignment({required this.captainId, required this.reasonCode, this.notes});
  final String captainId;
  final String reasonCode;
  final String? notes;
  factory TripReassignment.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripReassignment", json);
    return TripReassignment(
    captainId: json["captainId"] as String,
    reasonCode: json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "captainId": captainId,
    "reasonCode": reasonCode,
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("TripReassignment", json);
    return json;
  }
}

