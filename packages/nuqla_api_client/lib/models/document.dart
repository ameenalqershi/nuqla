// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'attachment.dart';
final class Document {
  const Document({required this.id, required this.kind, required this.status, this.expiresAt, this.rejectionReason, this.file, this.reuploadInstructions, this.version});
  final String id;
  final String kind;
  final String status;
  final DateTime? expiresAt;
  final String? rejectionReason;
  final Attachment? file;
  final String? reuploadInstructions;
  final int? version;
  factory Document.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Document", json);
    return Document(
    id: json["id"] as String,
    kind: json["kind"] as String,
    status: json["status"] as String,
    expiresAt: json["expiresAt"] == null ? null : DateTime.parse(json["expiresAt"] as String),
    rejectionReason: json["rejectionReason"] == null ? null : json["rejectionReason"] as String,
    file: json["file"] == null ? null : Attachment.fromJson(json["file"] as Map<String, dynamic>),
    reuploadInstructions: json["reuploadInstructions"] == null ? null : json["reuploadInstructions"] as String,
    version: json["version"] == null ? null : json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "kind": kind,
    "status": status,
    if (expiresAt != null) "expiresAt": expiresAt!.toUtc().toIso8601String(),
    if (rejectionReason != null) "rejectionReason": rejectionReason!,
    if (file != null) "file": file!.toJson(),
    if (reuploadInstructions != null) "reuploadInstructions": reuploadInstructions!,
    if (version != null) "version": version!,
  };
    WireValidator.requireValid("Document", json);
    return json;
  }
}

