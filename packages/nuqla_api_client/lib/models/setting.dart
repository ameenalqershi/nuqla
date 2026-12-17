// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Setting {
  const Setting({required this.key, required this.value, required this.version, this.pendingValue, this.pendingByName, this.pendingMine, this.pendingExpiresAt});
  final String key;
  final String value;
  final int version;
  final String? pendingValue;
  final String? pendingByName;
  final bool? pendingMine;
  final DateTime? pendingExpiresAt;
  factory Setting.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Setting", json);
    return Setting(
    key: json["key"] as String,
    value: json["value"] as String,
    version: json["version"] as int,
    pendingValue: json["pendingValue"] == null ? null : json["pendingValue"] as String,
    pendingByName: json["pendingByName"] == null ? null : json["pendingByName"] as String,
    pendingMine: json["pendingMine"] == null ? null : json["pendingMine"] as bool,
    pendingExpiresAt: json["pendingExpiresAt"] == null ? null : DateTime.parse(json["pendingExpiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "key": key,
    "value": value,
    "version": version,
    if (pendingValue != null) "pendingValue": pendingValue!,
    if (pendingByName != null) "pendingByName": pendingByName!,
    if (pendingMine != null) "pendingMine": pendingMine!,
    if (pendingExpiresAt != null) "pendingExpiresAt": pendingExpiresAt!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("Setting", json);
    return json;
  }
}

