// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class PayoutMethod {
  const PayoutMethod({required this.id, required this.providerId, required this.label, required this.maskedAccount, required this.active, this.version});
  final String id;
  final String providerId;
  final String label;
  final String maskedAccount;
  final bool active;
  final int? version;
  factory PayoutMethod.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PayoutMethod", json);
    return PayoutMethod(
    id: json["id"] as String,
    providerId: json["providerId"] as String,
    label: json["label"] as String,
    maskedAccount: json["maskedAccount"] as String,
    active: json["active"] as bool,
    version: json["version"] == null ? null : json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "providerId": providerId,
    "label": label,
    "maskedAccount": maskedAccount,
    "active": active,
    if (version != null) "version": version!,
  };
    WireValidator.requireValid("PayoutMethod", json);
    return json;
  }
}

