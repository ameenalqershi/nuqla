// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class FareQuote {
  const FareQuote({required this.id, required this.categoryId, required this.categoryName, required this.seats, required this.amount, required this.distanceMeters, required this.durationSeconds, required this.pickupEtaMinSeconds, required this.pickupEtaMaxSeconds, required this.available, required this.expiresAt, required this.tariffVersion});
  final String id;
  final String categoryId;
  final String categoryName;
  final int seats;
  final Money amount;
  final int distanceMeters;
  final int durationSeconds;
  final int pickupEtaMinSeconds;
  final int pickupEtaMaxSeconds;
  final bool available;
  final DateTime expiresAt;
  final int tariffVersion;
  factory FareQuote.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FareQuote", json);
    return FareQuote(
    id: json["id"] as String,
    categoryId: json["categoryId"] as String,
    categoryName: json["categoryName"] as String,
    seats: json["seats"] as int,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    distanceMeters: json["distanceMeters"] as int,
    durationSeconds: json["durationSeconds"] as int,
    pickupEtaMinSeconds: json["pickupEtaMinSeconds"] as int,
    pickupEtaMaxSeconds: json["pickupEtaMaxSeconds"] as int,
    available: json["available"] as bool,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    tariffVersion: json["tariffVersion"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "categoryId": categoryId,
    "categoryName": categoryName,
    "seats": seats,
    "amount": amount.toJson(),
    "distanceMeters": distanceMeters,
    "durationSeconds": durationSeconds,
    "pickupEtaMinSeconds": pickupEtaMinSeconds,
    "pickupEtaMaxSeconds": pickupEtaMaxSeconds,
    "available": available,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "tariffVersion": tariffVersion,
  };
    WireValidator.requireValid("FareQuote", json);
    return json;
  }
}

