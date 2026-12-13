// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class CaptainRegistration {
  const CaptainRegistration({required this.fullName, required this.cityId});
  final String fullName;
  final String cityId;
  factory CaptainRegistration.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainRegistration", json);
    return CaptainRegistration(
    fullName: json["fullName"] as String,
    cityId: json["cityId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "fullName": fullName,
    "cityId": cityId,
  };
    WireValidator.requireValid("CaptainRegistration", json);
    return json;
  }
}

