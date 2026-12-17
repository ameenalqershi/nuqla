// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class SettingInput {
  const SettingInput({required this.value, this.approve});
  final String value;
  final bool? approve;
  factory SettingInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SettingInput", json);
    return SettingInput(
    value: json["value"] as String,
    approve: json["approve"] == null ? null : json["approve"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "value": value,
    if (approve != null) "approve": approve!,
  };
    WireValidator.requireValid("SettingInput", json);
    return json;
  }
}

