// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class NoticeConfirmation {
  const NoticeConfirmation({required this.previewId});
  final String previewId;
  factory NoticeConfirmation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("NoticeConfirmation", json);
    return NoticeConfirmation(
    previewId: json["previewId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "previewId": previewId,
  };
    WireValidator.requireValid("NoticeConfirmation", json);
    return json;
  }
}

