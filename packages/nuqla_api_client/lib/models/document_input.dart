// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class DocumentInput {
  const DocumentInput({required this.kind, required this.uploadId, this.expiresAt});
  final String kind;
  final String uploadId;
  final DateTime? expiresAt;
  factory DocumentInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DocumentInput", json);
    return DocumentInput(
    kind: json["kind"] as String,
    uploadId: json["uploadId"] as String,
    expiresAt: json["expiresAt"] == null ? null : DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "kind": kind,
    "uploadId": uploadId,
    if (expiresAt != null) "expiresAt": expiresAt!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("DocumentInput", json);
    return json;
  }
}

