// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class TripAction {
  const TripAction({required this.action, this.reasonCode, this.startCode, this.captainId, this.cancellationQuoteId});
  final String action;
  final String? reasonCode;
  final String? startCode;
  final String? captainId;
  final String? cancellationQuoteId;
  factory TripAction.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripAction", json);
    return TripAction(
    action: json["action"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    startCode: json["startCode"] == null ? null : json["startCode"] as String,
    captainId: json["captainId"] == null ? null : json["captainId"] as String,
    cancellationQuoteId: json["cancellationQuoteId"] == null ? null : json["cancellationQuoteId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "action": action,
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (startCode != null) "startCode": startCode!,
    if (captainId != null) "captainId": captainId!,
    if (cancellationQuoteId != null) "cancellationQuoteId": cancellationQuoteId!,
  };
    WireValidator.requireValid("TripAction", json);
    return json;
  }
}

