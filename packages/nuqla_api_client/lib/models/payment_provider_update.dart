// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class PaymentProviderUpdate {
  const PaymentProviderUpdate({required this.enabled, required this.mode});
  final bool enabled;
  final String mode;
  factory PaymentProviderUpdate.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentProviderUpdate", json);
    return PaymentProviderUpdate(
    enabled: json["enabled"] as bool,
    mode: json["mode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "enabled": enabled,
    "mode": mode,
  };
    WireValidator.requireValid("PaymentProviderUpdate", json);
    return json;
  }
}

