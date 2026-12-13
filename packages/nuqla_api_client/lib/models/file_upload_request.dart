// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class FileUploadRequest {
  const FileUploadRequest({required this.fileName, required this.contentType, required this.sizeBytes, required this.sha256, required this.purpose});
  final String fileName;
  final String contentType;
  final int sizeBytes;
  final String sha256;
  final String purpose;
  factory FileUploadRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FileUploadRequest", json);
    return FileUploadRequest(
    fileName: json["fileName"] as String,
    contentType: json["contentType"] as String,
    sizeBytes: json["sizeBytes"] as int,
    sha256: json["sha256"] as String,
    purpose: json["purpose"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "fileName": fileName,
    "contentType": contentType,
    "sizeBytes": sizeBytes,
    "sha256": sha256,
    "purpose": purpose,
  };
    WireValidator.requireValid("FileUploadRequest", json);
    return json;
  }
}

