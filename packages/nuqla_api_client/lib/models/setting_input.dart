// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class SettingInput {
  const SettingInput({required this.value});
  final String value;
  factory SettingInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SettingInput", json);
    return SettingInput(
    value: json["value"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "value": value,
  };
    WireValidator.requireValid("SettingInput", json);
    return json;
  }
}

