// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class Wallet {
  const Wallet({required this.id, required this.available, required this.held, required this.version, required this.updatedAt});
  final String id;
  final Money available;
  final Money held;
  final int version;
  final DateTime updatedAt;
  factory Wallet.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Wallet", json);
    return Wallet(
    id: json["id"] as String,
    available: Money.fromJson(json["available"] as Map<String, dynamic>),
    held: Money.fromJson(json["held"] as Map<String, dynamic>),
    version: json["version"] as int,
    updatedAt: DateTime.parse(json["updatedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "available": available.toJson(),
    "held": held.toJson(),
    "version": version,
    "updatedAt": updatedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("Wallet", json);
    return json;
  }
}

