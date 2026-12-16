// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class StaffActivation {
  const StaffActivation({required this.totpSecret, required this.totpUri});
  final String totpSecret;
  final String totpUri;
  factory StaffActivation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffActivation", json);
    return StaffActivation(
    totpSecret: json["totpSecret"] as String,
    totpUri: json["totpUri"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "totpSecret": totpSecret,
    "totpUri": totpUri,
  };
    WireValidator.requireValid("StaffActivation", json);
    return json;
  }
}

