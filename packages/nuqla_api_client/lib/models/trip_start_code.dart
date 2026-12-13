// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class TripStartCode {
  const TripStartCode({required this.code, required this.expiresAt});
  final String code;
  final DateTime expiresAt;
  factory TripStartCode.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripStartCode", json);
    return TripStartCode(
    code: json["code"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "code": code,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("TripStartCode", json);
    return json;
  }
}

