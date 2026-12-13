// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class UploadHeader {
  const UploadHeader({required this.name, required this.value});
  final String name;
  final String value;
  factory UploadHeader.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("UploadHeader", json);
    return UploadHeader(
    name: json["name"] as String,
    value: json["value"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "name": name,
    "value": value,
  };
    WireValidator.requireValid("UploadHeader", json);
    return json;
  }
}

