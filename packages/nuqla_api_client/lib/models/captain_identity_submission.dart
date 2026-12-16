// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class CaptainIdentitySubmission {
  const CaptainIdentitySubmission({required this.nationalNumber, required this.identityUploadId, required this.drivingLicenseUploadId, required this.identityExpiresAt, required this.drivingLicenseExpiresAt});
  final String nationalNumber;
  final String identityUploadId;
  final String drivingLicenseUploadId;
  final DateTime identityExpiresAt;
  final DateTime drivingLicenseExpiresAt;
  factory CaptainIdentitySubmission.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainIdentitySubmission", json);
    return CaptainIdentitySubmission(
    nationalNumber: json["nationalNumber"] as String,
    identityUploadId: json["identityUploadId"] as String,
    drivingLicenseUploadId: json["drivingLicenseUploadId"] as String,
    identityExpiresAt: DateTime.parse(json["identityExpiresAt"] as String),
    drivingLicenseExpiresAt: DateTime.parse(json["drivingLicenseExpiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "nationalNumber": nationalNumber,
    "identityUploadId": identityUploadId,
    "drivingLicenseUploadId": drivingLicenseUploadId,
    "identityExpiresAt": identityExpiresAt.toUtc().toIso8601String(),
    "drivingLicenseExpiresAt": drivingLicenseExpiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("CaptainIdentitySubmission", json);
    return json;
  }
}

