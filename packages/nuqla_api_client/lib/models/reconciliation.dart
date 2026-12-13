// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class Reconciliation {
  const Reconciliation({required this.id, required this.providerName, required this.internalReference, required this.providerReference, required this.internalAmount, required this.providerAmount, required this.status, required this.version});
  final String id;
  final String providerName;
  final String internalReference;
  final String providerReference;
  final Money internalAmount;
  final Money providerAmount;
  final String status;
  final int version;
  factory Reconciliation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Reconciliation", json);
    return Reconciliation(
    id: json["id"] as String,
    providerName: json["providerName"] as String,
    internalReference: json["internalReference"] as String,
    providerReference: json["providerReference"] as String,
    internalAmount: Money.fromJson(json["internalAmount"] as Map<String, dynamic>),
    providerAmount: Money.fromJson(json["providerAmount"] as Map<String, dynamic>),
    status: json["status"] as String,
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "providerName": providerName,
    "internalReference": internalReference,
    "providerReference": providerReference,
    "internalAmount": internalAmount.toJson(),
    "providerAmount": providerAmount.toJson(),
    "status": status,
    "version": version,
  };
    WireValidator.requireValid("Reconciliation", json);
    return json;
  }
}

