// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class PaymentMethod {
  const PaymentMethod({required this.id, required this.kind, required this.label, required this.enabled, this.providerId, this.providerName});
  final String id;
  final String kind;
  final String label;
  final bool enabled;
  final String? providerId;
  final String? providerName;
  factory PaymentMethod.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentMethod", json);
    return PaymentMethod(
    id: json["id"] as String,
    kind: json["kind"] as String,
    label: json["label"] as String,
    enabled: json["enabled"] as bool,
    providerId: json["providerId"] == null ? null : json["providerId"] as String,
    providerName: json["providerName"] == null ? null : json["providerName"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "kind": kind,
    "label": label,
    "enabled": enabled,
    if (providerId != null) "providerId": providerId!,
    if (providerName != null) "providerName": providerName!,
  };
    WireValidator.requireValid("PaymentMethod", json);
    return json;
  }
}

