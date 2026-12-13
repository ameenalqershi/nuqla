// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class TransferRequest {
  const TransferRequest({required this.quoteId});
  final String quoteId;
  factory TransferRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TransferRequest", json);
    return TransferRequest(
    quoteId: json["quoteId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "quoteId": quoteId,
  };
    WireValidator.requireValid("TransferRequest", json);
    return json;
  }
}

