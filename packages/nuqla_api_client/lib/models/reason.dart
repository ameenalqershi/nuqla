// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Reason {
  const Reason({required this.reasonCode, this.notes});
  final String reasonCode;
  final String? notes;
  factory Reason.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Reason", json);
    return Reason(
    reasonCode: json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "reasonCode": reasonCode,
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("Reason", json);
    return json;
  }
}

