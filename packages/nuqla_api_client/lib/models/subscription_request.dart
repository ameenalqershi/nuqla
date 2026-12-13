// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class SubscriptionRequest {
  const SubscriptionRequest({required this.kind, this.resourceId});
  final String kind;
  final String? resourceId;
  factory SubscriptionRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SubscriptionRequest", json);
    return SubscriptionRequest(
    kind: json["kind"] as String,
    resourceId: json["resourceId"] == null ? null : json["resourceId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "kind": kind,
    if (resourceId != null) "resourceId": resourceId!,
  };
    WireValidator.requireValid("SubscriptionRequest", json);
    return json;
  }
}

