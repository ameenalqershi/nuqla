// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class AccountAction {
  const AccountAction({required this.action, required this.reasonCode, this.until, this.notes});
  final String action;
  final String reasonCode;
  final DateTime? until;
  final String? notes;
  factory AccountAction.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AccountAction", json);
    return AccountAction(
    action: json["action"] as String,
    reasonCode: json["reasonCode"] as String,
    until: json["until"] == null ? null : DateTime.parse(json["until"] as String),
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "action": action,
    "reasonCode": reasonCode,
    if (until != null) "until": until!.toUtc().toIso8601String(),
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("AccountAction", json);
    return json;
  }
}

