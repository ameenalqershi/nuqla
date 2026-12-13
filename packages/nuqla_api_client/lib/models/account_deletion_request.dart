// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class AccountDeletionRequest {
  const AccountDeletionRequest({this.reasonCode, this.notes, required this.challengeId, required this.code});
  final String? reasonCode;
  final String? notes;
  final String challengeId;
  final String code;
  factory AccountDeletionRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AccountDeletionRequest", json);
    return AccountDeletionRequest(
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
    challengeId: json["challengeId"] as String,
    code: json["code"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (notes != null) "notes": notes!,
    "challengeId": challengeId,
    "code": code,
  };
    WireValidator.requireValid("AccountDeletionRequest", json);
    return json;
  }
}

