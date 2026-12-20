// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'address.dart';
import 'fare_quote.dart';
import 'money.dart';
import 'payment_method.dart';
import 'trip_party.dart';
import 'trip_status_event.dart';
import 'trip_vehicle.dart';
final class Trip {
  const Trip({required this.id, required this.referenceNumber, required this.riderId, this.captainId, required this.rider, this.captain, this.vehicle, this.pickupEtaSeconds, this.dropoffEtaSeconds, required this.paymentMethod, required this.timeline, required this.bookedAt, this.completedAt, required this.status, required this.pickup, required this.destination, required this.quote, this.finalFare, required this.paymentStatus, required this.version, required this.updatedAt, this.actualDistanceMeters, this.actualDurationSeconds, this.arrivedAt, this.startedAt, this.waitStartedAt, this.cancellationReasonCode, this.pickupDistanceMeters, this.remainingDistanceMeters, this.discount, this.fareBasis});
  final String id;
  final String referenceNumber;
  final String riderId;
  final String? captainId;
  final TripParty rider;
  final TripParty? captain;
  final TripVehicle? vehicle;
  final int? pickupEtaSeconds;
  final int? dropoffEtaSeconds;
  final PaymentMethod paymentMethod;
  final List<TripStatusEvent> timeline;
  final DateTime bookedAt;
  final DateTime? completedAt;
  final String status;
  final Address pickup;
  final Address destination;
  final FareQuote quote;
  final Money? finalFare;
  final String paymentStatus;
  final int version;
  final DateTime updatedAt;
  final int? actualDistanceMeters;
  final int? actualDurationSeconds;
  final DateTime? arrivedAt;
  final DateTime? startedAt;
  final DateTime? waitStartedAt;
  final String? cancellationReasonCode;
  final int? pickupDistanceMeters;
  final int? remainingDistanceMeters;
  final Money? discount;
  final String? fareBasis;
  factory Trip.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Trip", json);
    return Trip(
    id: json["id"] as String,
    referenceNumber: json["referenceNumber"] as String,
    riderId: json["riderId"] as String,
    captainId: json["captainId"] == null ? null : json["captainId"] as String,
    rider: TripParty.fromJson(json["rider"] as Map<String, dynamic>),
    captain: json["captain"] == null ? null : TripParty.fromJson(json["captain"] as Map<String, dynamic>),
    vehicle: json["vehicle"] == null ? null : TripVehicle.fromJson(json["vehicle"] as Map<String, dynamic>),
    pickupEtaSeconds: json["pickupEtaSeconds"] == null ? null : json["pickupEtaSeconds"] as int,
    dropoffEtaSeconds: json["dropoffEtaSeconds"] == null ? null : json["dropoffEtaSeconds"] as int,
    paymentMethod: PaymentMethod.fromJson(json["paymentMethod"] as Map<String, dynamic>),
    timeline: (json["timeline"] as List<dynamic>).map((e) => TripStatusEvent.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    bookedAt: DateTime.parse(json["bookedAt"] as String),
    completedAt: json["completedAt"] == null ? null : DateTime.parse(json["completedAt"] as String),
    status: json["status"] as String,
    pickup: Address.fromJson(json["pickup"] as Map<String, dynamic>),
    destination: Address.fromJson(json["destination"] as Map<String, dynamic>),
    quote: FareQuote.fromJson(json["quote"] as Map<String, dynamic>),
    finalFare: json["finalFare"] == null ? null : Money.fromJson(json["finalFare"] as Map<String, dynamic>),
    paymentStatus: json["paymentStatus"] as String,
    version: json["version"] as int,
    updatedAt: DateTime.parse(json["updatedAt"] as String),
    actualDistanceMeters: json["actualDistanceMeters"] == null ? null : json["actualDistanceMeters"] as int,
    actualDurationSeconds: json["actualDurationSeconds"] == null ? null : json["actualDurationSeconds"] as int,
    arrivedAt: json["arrivedAt"] == null ? null : DateTime.parse(json["arrivedAt"] as String),
    startedAt: json["startedAt"] == null ? null : DateTime.parse(json["startedAt"] as String),
    waitStartedAt: json["waitStartedAt"] == null ? null : DateTime.parse(json["waitStartedAt"] as String),
    cancellationReasonCode: json["cancellationReasonCode"] == null ? null : json["cancellationReasonCode"] as String,
    pickupDistanceMeters: json["pickupDistanceMeters"] == null ? null : json["pickupDistanceMeters"] as int,
    remainingDistanceMeters: json["remainingDistanceMeters"] == null ? null : json["remainingDistanceMeters"] as int,
    discount: json["discount"] == null ? null : Money.fromJson(json["discount"] as Map<String, dynamic>),
    fareBasis: json["fareBasis"] == null ? null : json["fareBasis"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "referenceNumber": referenceNumber,
    "riderId": riderId,
    if (captainId != null) "captainId": captainId!,
    "rider": rider.toJson(),
    if (captain != null) "captain": captain!.toJson(),
    if (vehicle != null) "vehicle": vehicle!.toJson(),
    if (pickupEtaSeconds != null) "pickupEtaSeconds": pickupEtaSeconds!,
    if (dropoffEtaSeconds != null) "dropoffEtaSeconds": dropoffEtaSeconds!,
    "paymentMethod": paymentMethod.toJson(),
    "timeline": timeline.map((e) => e.toJson()).toList(growable: false),
    "bookedAt": bookedAt.toUtc().toIso8601String(),
    if (completedAt != null) "completedAt": completedAt!.toUtc().toIso8601String(),
    "status": status,
    "pickup": pickup.toJson(),
    "destination": destination.toJson(),
    "quote": quote.toJson(),
    if (finalFare != null) "finalFare": finalFare!.toJson(),
    "paymentStatus": paymentStatus,
    "version": version,
    "updatedAt": updatedAt.toUtc().toIso8601String(),
    if (actualDistanceMeters != null) "actualDistanceMeters": actualDistanceMeters!,
    if (actualDurationSeconds != null) "actualDurationSeconds": actualDurationSeconds!,
    if (arrivedAt != null) "arrivedAt": arrivedAt!.toUtc().toIso8601String(),
    if (startedAt != null) "startedAt": startedAt!.toUtc().toIso8601String(),
    if (waitStartedAt != null) "waitStartedAt": waitStartedAt!.toUtc().toIso8601String(),
    if (cancellationReasonCode != null) "cancellationReasonCode": cancellationReasonCode!,
    if (pickupDistanceMeters != null) "pickupDistanceMeters": pickupDistanceMeters!,
    if (remainingDistanceMeters != null) "remainingDistanceMeters": remainingDistanceMeters!,
    if (discount != null) "discount": discount!.toJson(),
    if (fareBasis != null) "fareBasis": fareBasis!,
  };
    WireValidator.requireValid("Trip", json);
    return json;
  }
}

