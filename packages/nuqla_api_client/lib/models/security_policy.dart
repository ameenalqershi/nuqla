// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class SecurityPolicy {
  const SecurityPolicy({required this.staffMfaRequired, required this.sessionMinutes, required this.maxLoginAttempts, required this.financialApprovalRequired, required this.version});
  final bool staffMfaRequired;
  final int sessionMinutes;
  final int maxLoginAttempts;
  final bool financialApprovalRequired;
  final int version;
  factory SecurityPolicy.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SecurityPolicy", json);
    return SecurityPolicy(
    staffMfaRequired: json["staffMfaRequired"] as bool,
    sessionMinutes: json["sessionMinutes"] as int,
    maxLoginAttempts: json["maxLoginAttempts"] as int,
    financialApprovalRequired: json["financialApprovalRequired"] as bool,
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "staffMfaRequired": staffMfaRequired,
    "sessionMinutes": sessionMinutes,
    "maxLoginAttempts": maxLoginAttempts,
    "financialApprovalRequired": financialApprovalRequired,
    "version": version,
  };
    WireValidator.requireValid("SecurityPolicy", json);
    return json;
  }
}

