// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class UploadState {
  const UploadState({required this.uploadId, required this.status, this.attachmentId, this.failureCode});
  final String uploadId;
  final String status;
  final String? attachmentId;
  final String? failureCode;
  factory UploadState.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("UploadState", json);
    return UploadState(
    uploadId: json["uploadId"] as String,
    status: json["status"] as String,
    attachmentId: json["attachmentId"] == null ? null : json["attachmentId"] as String,
    failureCode: json["failureCode"] == null ? null : json["failureCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "uploadId": uploadId,
    "status": status,
    if (attachmentId != null) "attachmentId": attachmentId!,
    if (failureCode != null) "failureCode": failureCode!,
  };
    WireValidator.requireValid("UploadState", json);
    return json;
  }
}

