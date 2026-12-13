// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class CancellationRequest {
  const CancellationRequest({required this.reasonCode});
  final String reasonCode;
  factory CancellationRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CancellationRequest", json);
    return CancellationRequest(
    reasonCode: json["reasonCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "reasonCode": reasonCode,
  };
    WireValidator.requireValid("CancellationRequest", json);
    return json;
  }
}

