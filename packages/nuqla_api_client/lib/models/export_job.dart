// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class ExportJob {
  const ExportJob({required this.id, required this.status, this.downloadUrl, this.expiresAt});
  final String id;
  final String status;
  final String? downloadUrl;
  final DateTime? expiresAt;
  factory ExportJob.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ExportJob", json);
    return ExportJob(
    id: json["id"] as String,
    status: json["status"] as String,
    downloadUrl: json["downloadUrl"] == null ? null : json["downloadUrl"] as String,
    expiresAt: json["expiresAt"] == null ? null : DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "status": status,
    if (downloadUrl != null) "downloadUrl": downloadUrl!,
    if (expiresAt != null) "expiresAt": expiresAt!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ExportJob", json);
    return json;
  }
}

