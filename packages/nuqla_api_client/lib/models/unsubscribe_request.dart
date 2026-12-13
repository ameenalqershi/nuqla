// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class UnsubscribeRequest {
  const UnsubscribeRequest({required this.streamId});
  final String streamId;
  factory UnsubscribeRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("UnsubscribeRequest", json);
    return UnsubscribeRequest(
    streamId: json["streamId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "streamId": streamId,
  };
    WireValidator.requireValid("UnsubscribeRequest", json);
    return json;
  }
}

