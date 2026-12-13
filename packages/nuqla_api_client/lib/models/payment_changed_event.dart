// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'stream_event_header.dart';
final class PaymentChangedEvent {
  const PaymentChangedEvent({required this.header, required this.paymentId, required this.status});
  final StreamEventHeader header;
  final String paymentId;
  final String status;
  factory PaymentChangedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentChangedEvent", json);
    return PaymentChangedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    paymentId: json["paymentId"] as String,
    status: json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "paymentId": paymentId,
    "status": status,
  };
    WireValidator.requireValid("PaymentChangedEvent", json);
    return json;
  }
}

