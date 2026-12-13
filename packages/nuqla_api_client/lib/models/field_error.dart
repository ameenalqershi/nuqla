// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class FieldError {
  const FieldError({required this.field, required this.code, this.message});
  final String field;
  final String code;
  final String? message;
  factory FieldError.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FieldError", json);
    return FieldError(
    field: json["field"] as String,
    code: json["code"] as String,
    message: json["message"] == null ? null : json["message"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "field": field,
    "code": code,
    if (message != null) "message": message!,
  };
    WireValidator.requireValid("FieldError", json);
    return json;
  }
}

