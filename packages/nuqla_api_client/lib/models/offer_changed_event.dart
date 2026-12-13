// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'stream_event_header.dart';
final class OfferChangedEvent {
  const OfferChangedEvent({required this.header, required this.offerId, required this.status, required this.expiresAt});
  final StreamEventHeader header;
  final String offerId;
  final String status;
  final DateTime expiresAt;
  factory OfferChangedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("OfferChangedEvent", json);
    return OfferChangedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    offerId: json["offerId"] as String,
    status: json["status"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "offerId": offerId,
    "status": status,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("OfferChangedEvent", json);
    return json;
  }
}

