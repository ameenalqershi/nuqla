// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class SubscriptionReceipt {
  const SubscriptionReceipt({required this.streamId, required this.sequence, required this.resourceVersion});
  final String streamId;
  final int sequence;
  final int resourceVersion;
  factory SubscriptionReceipt.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SubscriptionReceipt", json);
    return SubscriptionReceipt(
    streamId: json["streamId"] as String,
    sequence: json["sequence"] as int,
    resourceVersion: json["resourceVersion"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "streamId": streamId,
    "sequence": sequence,
    "resourceVersion": resourceVersion,
  };
    WireValidator.requireValid("SubscriptionReceipt", json);
    return json;
  }
}

