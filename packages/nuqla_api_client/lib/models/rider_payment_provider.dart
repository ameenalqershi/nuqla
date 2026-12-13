// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class RiderPaymentProvider {
  const RiderPaymentProvider({required this.id, required this.name, required this.enabled});
  final String id;
  final String name;
  final bool enabled;
  factory RiderPaymentProvider.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RiderPaymentProvider", json);
    return RiderPaymentProvider(
    id: json["id"] as String,
    name: json["name"] as String,
    enabled: json["enabled"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "name": name,
    "enabled": enabled,
  };
    WireValidator.requireValid("RiderPaymentProvider", json);
    return json;
  }
}

