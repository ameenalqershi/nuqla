// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'zone_input.dart';
final class ZoneProposal {
  const ZoneProposal({required this.id, this.zoneId, this.zoneVersion, required this.requesterId, this.requesterName, required this.input, required this.expiresAt});
  final String id;
  final String? zoneId;
  final int? zoneVersion;
  final String requesterId;
  final String? requesterName;
  final ZoneInput input;
  final DateTime expiresAt;
  factory ZoneProposal.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZoneProposal", json);
    return ZoneProposal(
    id: json["id"] as String,
    zoneId: json["zoneId"] == null ? null : json["zoneId"] as String,
    zoneVersion: json["zoneVersion"] == null ? null : json["zoneVersion"] as int,
    requesterId: json["requesterId"] as String,
    requesterName: json["requesterName"] == null ? null : json["requesterName"] as String,
    input: ZoneInput.fromJson(json["input"] as Map<String, dynamic>),
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    if (zoneId != null) "zoneId": zoneId!,
    if (zoneVersion != null) "zoneVersion": zoneVersion!,
    "requesterId": requesterId,
    if (requesterName != null) "requesterName": requesterName!,
    "input": input.toJson(),
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ZoneProposal", json);
    return json;
  }
}

