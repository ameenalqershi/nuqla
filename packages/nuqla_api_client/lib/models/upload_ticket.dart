// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'upload_header.dart';
final class UploadTicket {
  const UploadTicket({required this.uploadId, required this.uploadUrl, required this.expiresAt, required this.method, required this.contentType, required this.requiredHeaders});
  final String uploadId;
  final String uploadUrl;
  final DateTime expiresAt;
  final String method;
  final String contentType;
  final List<UploadHeader> requiredHeaders;
  factory UploadTicket.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("UploadTicket", json);
    return UploadTicket(
    uploadId: json["uploadId"] as String,
    uploadUrl: json["uploadUrl"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    method: json["method"] as String,
    contentType: json["contentType"] as String,
    requiredHeaders: (json["requiredHeaders"] as List<dynamic>).map((e) => UploadHeader.fromJson(e as Map<String, dynamic>)).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "uploadId": uploadId,
    "uploadUrl": uploadUrl,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "method": method,
    "contentType": contentType,
    "requiredHeaders": requiredHeaders.map((e) => e.toJson()).toList(growable: false),
  };
    WireValidator.requireValid("UploadTicket", json);
    return json;
  }
}

