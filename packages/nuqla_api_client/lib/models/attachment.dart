// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Attachment {
  const Attachment({required this.id, required this.fileName, required this.contentType, required this.sizeBytes});
  final String id;
  final String fileName;
  final String contentType;
  final int sizeBytes;
  factory Attachment.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Attachment", json);
    return Attachment(
    id: json["id"] as String,
    fileName: json["fileName"] as String,
    contentType: json["contentType"] as String,
    sizeBytes: json["sizeBytes"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "fileName": fileName,
    "contentType": contentType,
    "sizeBytes": sizeBytes,
  };
    WireValidator.requireValid("Attachment", json);
    return json;
  }
}

