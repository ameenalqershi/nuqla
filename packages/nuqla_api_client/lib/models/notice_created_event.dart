// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'stream_event_header.dart';
final class NoticeCreatedEvent {
  const NoticeCreatedEvent({required this.header, required this.noticeId});
  final StreamEventHeader header;
  final String noticeId;
  factory NoticeCreatedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("NoticeCreatedEvent", json);
    return NoticeCreatedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    noticeId: json["noticeId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "noticeId": noticeId,
  };
    WireValidator.requireValid("NoticeCreatedEvent", json);
    return json;
  }
}

