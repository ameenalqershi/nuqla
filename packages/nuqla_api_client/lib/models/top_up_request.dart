// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class TopUpRequest {
  const TopUpRequest({required this.quoteId});
  final String quoteId;
  factory TopUpRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TopUpRequest", json);
    return TopUpRequest(
    quoteId: json["quoteId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "quoteId": quoteId,
  };
    WireValidator.requireValid("TopUpRequest", json);
    return json;
  }
}

