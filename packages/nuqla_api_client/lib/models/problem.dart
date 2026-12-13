// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'field_error.dart';
final class Problem {
  const Problem({required this.typeValue, required this.title, required this.status, this.detail, this.instance, required this.code, required this.traceId, this.fieldErrors, this.retryAfterSeconds});
  final String typeValue;
  final String title;
  final int status;
  final String? detail;
  final String? instance;
  final String code;
  final String traceId;
  final List<FieldError>? fieldErrors;
  final int? retryAfterSeconds;
  factory Problem.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Problem", json);
    return Problem(
    typeValue: json["type"] as String,
    title: json["title"] as String,
    status: json["status"] as int,
    detail: json["detail"] == null ? null : json["detail"] as String,
    instance: json["instance"] == null ? null : json["instance"] as String,
    code: json["code"] as String,
    traceId: json["traceId"] as String,
    fieldErrors: json["fieldErrors"] == null ? null : (json["fieldErrors"] as List<dynamic>).map((e) => FieldError.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    retryAfterSeconds: json["retryAfterSeconds"] == null ? null : json["retryAfterSeconds"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "type": typeValue,
    "title": title,
    "status": status,
    if (detail != null) "detail": detail!,
    if (instance != null) "instance": instance!,
    "code": code,
    "traceId": traceId,
    if (fieldErrors != null) "fieldErrors": fieldErrors!.map((e) => e.toJson()).toList(growable: false),
    if (retryAfterSeconds != null) "retryAfterSeconds": retryAfterSeconds!,
  };
    WireValidator.requireValid("Problem", json);
    return json;
  }
}

