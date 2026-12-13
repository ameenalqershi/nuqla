// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class PaymentProviderStatus {
  const PaymentProviderStatus({required this.id, required this.name, required this.status, required this.mode, this.lastReconciledAt, required this.successBasisPoints, required this.version, required this.enabled});
  final String id;
  final String name;
  final String status;
  final String mode;
  final DateTime? lastReconciledAt;
  final int successBasisPoints;
  final int version;
  final bool enabled;
  factory PaymentProviderStatus.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentProviderStatus", json);
    return PaymentProviderStatus(
    id: json["id"] as String,
    name: json["name"] as String,
    status: json["status"] as String,
    mode: json["mode"] as String,
    lastReconciledAt: json["lastReconciledAt"] == null ? null : DateTime.parse(json["lastReconciledAt"] as String),
    successBasisPoints: json["successBasisPoints"] as int,
    version: json["version"] as int,
    enabled: json["enabled"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "name": name,
    "status": status,
    "mode": mode,
    if (lastReconciledAt != null) "lastReconciledAt": lastReconciledAt!.toUtc().toIso8601String(),
    "successBasisPoints": successBasisPoints,
    "version": version,
    "enabled": enabled,
  };
    WireValidator.requireValid("PaymentProviderStatus", json);
    return json;
  }
}

