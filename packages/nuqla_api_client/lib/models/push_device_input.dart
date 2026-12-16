// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class PushDeviceInput {
  const PushDeviceInput({required this.token, required this.platform});
  final String token;
  final String platform;
  factory PushDeviceInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PushDeviceInput", json);
    return PushDeviceInput(
    token: json["token"] as String,
    platform: json["platform"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "token": token,
    "platform": platform,
  };
    WireValidator.requireValid("PushDeviceInput", json);
    return json;
  }
}

