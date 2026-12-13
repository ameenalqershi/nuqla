// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'address.dart';
import 'money.dart';
final class TripOffer {
  const TripOffer({required this.id, required this.tripId, required this.pickup, required this.destination, required this.categoryName, required this.pickupDistanceMeters, required this.pickupEtaSeconds, required this.estimatedEarnings, required this.expiresAt, required this.version});
  final String id;
  final String tripId;
  final Address pickup;
  final Address destination;
  final String categoryName;
  final int pickupDistanceMeters;
  final int pickupEtaSeconds;
  final Money estimatedEarnings;
  final DateTime expiresAt;
  final int version;
  factory TripOffer.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripOffer", json);
    return TripOffer(
    id: json["id"] as String,
    tripId: json["tripId"] as String,
    pickup: Address.fromJson(json["pickup"] as Map<String, dynamic>),
    destination: Address.fromJson(json["destination"] as Map<String, dynamic>),
    categoryName: json["categoryName"] as String,
    pickupDistanceMeters: json["pickupDistanceMeters"] as int,
    pickupEtaSeconds: json["pickupEtaSeconds"] as int,
    estimatedEarnings: Money.fromJson(json["estimatedEarnings"] as Map<String, dynamic>),
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "tripId": tripId,
    "pickup": pickup.toJson(),
    "destination": destination.toJson(),
    "categoryName": categoryName,
    "pickupDistanceMeters": pickupDistanceMeters,
    "pickupEtaSeconds": pickupEtaSeconds,
    "estimatedEarnings": estimatedEarnings.toJson(),
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "version": version,
  };
    WireValidator.requireValid("TripOffer", json);
    return json;
  }
}

