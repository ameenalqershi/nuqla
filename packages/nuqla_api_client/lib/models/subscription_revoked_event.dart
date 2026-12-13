// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'stream_event_header.dart';
final class SubscriptionRevokedEvent {
  const SubscriptionRevokedEvent({required this.header, required this.reasonCode});
  final StreamEventHeader header;
  final String reasonCode;
  factory SubscriptionRevokedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SubscriptionRevokedEvent", json);
    return SubscriptionRevokedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    reasonCode: json["reasonCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "reasonCode": reasonCode,
  };
    WireValidator.requireValid("SubscriptionRevokedEvent", json);
    return json;
  }
}

