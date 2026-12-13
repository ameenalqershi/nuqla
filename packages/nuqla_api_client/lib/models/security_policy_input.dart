// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class SecurityPolicyInput {
  const SecurityPolicyInput({required this.staffMfaRequired, required this.sessionMinutes, required this.maxLoginAttempts, required this.financialApprovalRequired});
  final bool staffMfaRequired;
  final int sessionMinutes;
  final int maxLoginAttempts;
  final bool financialApprovalRequired;
  factory SecurityPolicyInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SecurityPolicyInput", json);
    return SecurityPolicyInput(
    staffMfaRequired: json["staffMfaRequired"] as bool,
    sessionMinutes: json["sessionMinutes"] as int,
    maxLoginAttempts: json["maxLoginAttempts"] as int,
    financialApprovalRequired: json["financialApprovalRequired"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "staffMfaRequired": staffMfaRequired,
    "sessionMinutes": sessionMinutes,
    "maxLoginAttempts": maxLoginAttempts,
    "financialApprovalRequired": financialApprovalRequired,
  };
    WireValidator.requireValid("SecurityPolicyInput", json);
    return json;
  }
}

