// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Setting {
  const Setting({required this.key, required this.value, required this.version});
  final String key;
  final String value;
  final int version;
  factory Setting.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Setting", json);
    return Setting(
    key: json["key"] as String,
    value: json["value"] as String,
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "key": key,
    "value": value,
    "version": version,
  };
    WireValidator.requireValid("Setting", json);
    return json;
  }
}

