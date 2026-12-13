// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'stream_event_header.dart';
final class WalletChangedEvent {
  const WalletChangedEvent({required this.header, required this.walletId});
  final StreamEventHeader header;
  final String walletId;
  factory WalletChangedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("WalletChangedEvent", json);
    return WalletChangedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    walletId: json["walletId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "walletId": walletId,
  };
    WireValidator.requireValid("WalletChangedEvent", json);
    return json;
  }
}

