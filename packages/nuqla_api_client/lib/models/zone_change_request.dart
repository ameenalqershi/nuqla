// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'zone_input.dart';
final class ZoneChangeRequest {
  const ZoneChangeRequest({this.zoneId, this.zoneVersion, required this.input});
  final String? zoneId;
  final int? zoneVersion;
  final ZoneInput input;
  factory ZoneChangeRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZoneChangeRequest", json);
    return ZoneChangeRequest(
    zoneId: json["zoneId"] == null ? null : json["zoneId"] as String,
    zoneVersion: json["zoneVersion"] == null ? null : json["zoneVersion"] as int,
    input: ZoneInput.fromJson(json["input"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    if (zoneId != null) "zoneId": zoneId!,
    if (zoneVersion != null) "zoneVersion": zoneVersion!,
    "input": input.toJson(),
  };
    WireValidator.requireValid("ZoneChangeRequest", json);
    return json;
  }
}

