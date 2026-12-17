// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'homeward_mode.dart';
import 'vehicle.dart';
final class Captain {
  const Captain({required this.id, required this.fullName, required this.phone, required this.status, required this.availability, this.vehicle, this.rating, required this.version, this.cityId, this.referenceNumber, this.homeward, this.breakUntil, this.resumeMode});
  final String id;
  final String fullName;
  final String phone;
  final String status;
  final String availability;
  final Vehicle? vehicle;
  final double? rating;
  final int version;
  final String? cityId;
  final String? referenceNumber;
  final HomewardMode? homeward;
  final DateTime? breakUntil;
  final String? resumeMode;
  factory Captain.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Captain", json);
    return Captain(
    id: json["id"] as String,
    fullName: json["fullName"] as String,
    phone: json["phone"] as String,
    status: json["status"] as String,
    availability: json["availability"] as String,
    vehicle: json["vehicle"] == null ? null : Vehicle.fromJson(json["vehicle"] as Map<String, dynamic>),
    rating: json["rating"] == null ? null : (json["rating"] as num).toDouble(),
    version: json["version"] as int,
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
    referenceNumber: json["referenceNumber"] == null ? null : json["referenceNumber"] as String,
    homeward: json["homeward"] == null ? null : HomewardMode.fromJson(json["homeward"] as Map<String, dynamic>),
    breakUntil: json["breakUntil"] == null ? null : DateTime.parse(json["breakUntil"] as String),
    resumeMode: json["resumeMode"] == null ? null : json["resumeMode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "fullName": fullName,
    "phone": phone,
    "status": status,
    "availability": availability,
    if (vehicle != null) "vehicle": vehicle!.toJson(),
    if (rating != null) "rating": rating!,
    "version": version,
    if (cityId != null) "cityId": cityId!,
    if (referenceNumber != null) "referenceNumber": referenceNumber!,
    if (homeward != null) "homeward": homeward!.toJson(),
    if (breakUntil != null) "breakUntil": breakUntil!.toUtc().toIso8601String(),
    if (resumeMode != null) "resumeMode": resumeMode!,
  };
    WireValidator.requireValid("Captain", json);
    return json;
  }
}

