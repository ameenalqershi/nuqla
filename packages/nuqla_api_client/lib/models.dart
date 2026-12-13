// Generated from docs/contracts/openapi.v1.json. Do not hand-edit.
import 'wire_validator.dart';
final class Problem {
  const Problem({required this.typeValue, required this.title, required this.status, this.detail, this.instance, required this.code, required this.traceId, this.fieldErrors, this.retryAfterSeconds});
  final String typeValue;
  final String title;
  final int status;
  final String? detail;
  final String? instance;
  final String code;
  final String traceId;
  final List<FieldError>? fieldErrors;
  final int? retryAfterSeconds;
  factory Problem.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Problem", json);
    return Problem(
    typeValue: json["type"] as String,
    title: json["title"] as String,
    status: json["status"] as int,
    detail: json["detail"] == null ? null : json["detail"] as String,
    instance: json["instance"] == null ? null : json["instance"] as String,
    code: json["code"] as String,
    traceId: json["traceId"] as String,
    fieldErrors: json["fieldErrors"] == null ? null : (json["fieldErrors"] as List<dynamic>).map((e) => FieldError.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    retryAfterSeconds: json["retryAfterSeconds"] == null ? null : json["retryAfterSeconds"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "type": typeValue,
    "title": title,
    "status": status,
    if (detail != null) "detail": detail!,
    if (instance != null) "instance": instance!,
    "code": code,
    "traceId": traceId,
    if (fieldErrors != null) "fieldErrors": fieldErrors!.map((e) => e.toJson()).toList(growable: false),
    if (retryAfterSeconds != null) "retryAfterSeconds": retryAfterSeconds!,
  };
    WireValidator.requireValid("Problem", json);
    return json;
  }
}

final class PageRequest {
  const PageRequest({this.cursor, required this.limit});
  final String? cursor;
  final int limit;
  factory PageRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PageRequest", json);
    return PageRequest(
    cursor: json["cursor"] == null ? null : json["cursor"] as String,
    limit: json["limit"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    if (cursor != null) "cursor": cursor!,
    "limit": limit,
  };
    WireValidator.requireValid("PageRequest", json);
    return json;
  }
}

final class Money {
  const Money({required this.minorUnits, required this.currency});
  final int minorUnits;
  final String currency;
  factory Money.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Money", json);
    return Money(
    minorUnits: json["minorUnits"] as int,
    currency: json["currency"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "minorUnits": minorUnits,
    "currency": currency,
  };
    WireValidator.requireValid("Money", json);
    return json;
  }
}

final class GeoPoint {
  const GeoPoint({required this.latitude, required this.longitude});
  final double latitude;
  final double longitude;
  factory GeoPoint.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("GeoPoint", json);
    return GeoPoint(
    latitude: (json["latitude"] as num).toDouble(),
    longitude: (json["longitude"] as num).toDouble(),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "latitude": latitude,
    "longitude": longitude,
  };
    WireValidator.requireValid("GeoPoint", json);
    return json;
  }
}

final class LocationUpdate {
  const LocationUpdate({required this.point, required this.recordedAt, required this.accuracyMeters, this.headingDegrees, this.speedMetersPerSecond, required this.sequence});
  final GeoPoint point;
  final DateTime recordedAt;
  final double accuracyMeters;
  final double? headingDegrees;
  final double? speedMetersPerSecond;
  final int sequence;
  factory LocationUpdate.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("LocationUpdate", json);
    return LocationUpdate(
    point: GeoPoint.fromJson(json["point"] as Map<String, dynamic>),
    recordedAt: DateTime.parse(json["recordedAt"] as String),
    accuracyMeters: (json["accuracyMeters"] as num).toDouble(),
    headingDegrees: json["headingDegrees"] == null ? null : (json["headingDegrees"] as num).toDouble(),
    speedMetersPerSecond: json["speedMetersPerSecond"] == null ? null : (json["speedMetersPerSecond"] as num).toDouble(),
    sequence: json["sequence"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "point": point.toJson(),
    "recordedAt": recordedAt.toUtc().toIso8601String(),
    "accuracyMeters": accuracyMeters,
    if (headingDegrees != null) "headingDegrees": headingDegrees!,
    if (speedMetersPerSecond != null) "speedMetersPerSecond": speedMetersPerSecond!,
    "sequence": sequence,
  };
    WireValidator.requireValid("LocationUpdate", json);
    return json;
  }
}

final class Address {
  const Address({required this.id, required this.label, required this.formattedAddress, required this.point});
  final String id;
  final String label;
  final String formattedAddress;
  final GeoPoint point;
  factory Address.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Address", json);
    return Address(
    id: json["id"] as String,
    label: json["label"] as String,
    formattedAddress: json["formattedAddress"] as String,
    point: GeoPoint.fromJson(json["point"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "label": label,
    "formattedAddress": formattedAddress,
    "point": point.toJson(),
  };
    WireValidator.requireValid("Address", json);
    return json;
  }
}

final class PlaceQuery {
  const PlaceQuery({required this.query, this.near});
  final String query;
  final GeoPoint? near;
  factory PlaceQuery.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PlaceQuery", json);
    return PlaceQuery(
    query: json["query"] as String,
    near: json["near"] == null ? null : GeoPoint.fromJson(json["near"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "query": query,
    if (near != null) "near": near!.toJson(),
  };
    WireValidator.requireValid("PlaceQuery", json);
    return json;
  }
}

final class SavePlace {
  const SavePlace({required this.label, required this.kind, required this.address});
  final String label;
  final String kind;
  final Address address;
  factory SavePlace.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SavePlace", json);
    return SavePlace(
    label: json["label"] as String,
    kind: json["kind"] as String,
    address: Address.fromJson(json["address"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "label": label,
    "kind": kind,
    "address": address.toJson(),
  };
    WireValidator.requireValid("SavePlace", json);
    return json;
  }
}

final class SavedPlace {
  const SavedPlace({required this.id, required this.kind, required this.label, required this.address, required this.version});
  final String id;
  final String kind;
  final String label;
  final Address address;
  final int version;
  factory SavedPlace.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SavedPlace", json);
    return SavedPlace(
    id: json["id"] as String,
    kind: json["kind"] as String,
    label: json["label"] as String,
    address: Address.fromJson(json["address"] as Map<String, dynamic>),
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "kind": kind,
    "label": label,
    "address": address.toJson(),
    "version": version,
  };
    WireValidator.requireValid("SavedPlace", json);
    return json;
  }
}

final class OtpRequest {
  const OtpRequest({required this.phone, required this.purpose, required this.role});
  final String phone;
  final String purpose;
  final String role;
  factory OtpRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("OtpRequest", json);
    return OtpRequest(
    phone: json["phone"] as String,
    purpose: json["purpose"] as String,
    role: json["role"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "phone": phone,
    "purpose": purpose,
    "role": role,
  };
    WireValidator.requireValid("OtpRequest", json);
    return json;
  }
}

final class OtpChallenge {
  const OtpChallenge({required this.challengeId, required this.expiresAt, required this.resendAfter});
  final String challengeId;
  final DateTime expiresAt;
  final DateTime resendAfter;
  factory OtpChallenge.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("OtpChallenge", json);
    return OtpChallenge(
    challengeId: json["challengeId"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    resendAfter: DateTime.parse(json["resendAfter"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "challengeId": challengeId,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "resendAfter": resendAfter.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("OtpChallenge", json);
    return json;
  }
}

final class OtpVerify {
  const OtpVerify({required this.challengeId, required this.code});
  final String challengeId;
  final String code;
  factory OtpVerify.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("OtpVerify", json);
    return OtpVerify(
    challengeId: json["challengeId"] as String,
    code: json["code"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "challengeId": challengeId,
    "code": code,
  };
    WireValidator.requireValid("OtpVerify", json);
    return json;
  }
}

final class AdminLogin {
  const AdminLogin({required this.email, required this.password, this.otpCode});
  final String email;
  final String password;
  final String? otpCode;
  factory AdminLogin.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AdminLogin", json);
    return AdminLogin(
    email: json["email"] as String,
    password: json["password"] as String,
    otpCode: json["otpCode"] == null ? null : json["otpCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "email": email,
    "password": password,
    if (otpCode != null) "otpCode": otpCode!,
  };
    WireValidator.requireValid("AdminLogin", json);
    return json;
  }
}

final class RefreshRequest {
  const RefreshRequest({required this.refreshToken});
  final String refreshToken;
  factory RefreshRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RefreshRequest", json);
    return RefreshRequest(
    refreshToken: json["refreshToken"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "refreshToken": refreshToken,
  };
    WireValidator.requireValid("RefreshRequest", json);
    return json;
  }
}

final class Session {
  const Session({required this.accessToken, required this.refreshToken, required this.expiresAt, required this.actorId, required this.role, required this.permissions});
  final String accessToken;
  final String refreshToken;
  final DateTime expiresAt;
  final String actorId;
  final String role;
  final List<String> permissions;
  factory Session.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Session", json);
    return Session(
    accessToken: json["accessToken"] as String,
    refreshToken: json["refreshToken"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    actorId: json["actorId"] as String,
    role: json["role"] as String,
    permissions: (json["permissions"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "accessToken": accessToken,
    "refreshToken": refreshToken,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "actorId": actorId,
    "role": role,
    "permissions": permissions.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("Session", json);
    return json;
  }
}

final class Profile {
  const Profile({required this.id, required this.fullName, required this.phone, this.email, this.emergencyPhone, required this.status, required this.version, this.cityId});
  final String id;
  final String fullName;
  final String phone;
  final String? email;
  final String? emergencyPhone;
  final String status;
  final int version;
  final String? cityId;
  factory Profile.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Profile", json);
    return Profile(
    id: json["id"] as String,
    fullName: json["fullName"] as String,
    phone: json["phone"] as String,
    email: json["email"] == null ? null : json["email"] as String,
    emergencyPhone: json["emergencyPhone"] == null ? null : json["emergencyPhone"] as String,
    status: json["status"] as String,
    version: json["version"] as int,
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "fullName": fullName,
    "phone": phone,
    if (email != null) "email": email!,
    if (emergencyPhone != null) "emergencyPhone": emergencyPhone!,
    "status": status,
    "version": version,
    if (cityId != null) "cityId": cityId!,
  };
    WireValidator.requireValid("Profile", json);
    return json;
  }
}

final class UpdateProfile {
  const UpdateProfile({required this.fullName, this.email, this.emergencyPhone});
  final String fullName;
  final String? email;
  final String? emergencyPhone;
  factory UpdateProfile.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("UpdateProfile", json);
    return UpdateProfile(
    fullName: json["fullName"] as String,
    email: json["email"] == null ? null : json["email"] as String,
    emergencyPhone: json["emergencyPhone"] == null ? null : json["emergencyPhone"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "fullName": fullName,
    if (email != null) "email": email!,
    if (emergencyPhone != null) "emergencyPhone": emergencyPhone!,
  };
    WireValidator.requireValid("UpdateProfile", json);
    return json;
  }
}

final class Preferences {
  const Preferences({required this.language, required this.pushEnabled, required this.marketingEnabled, this.autoTipBasisPoints});
  final String language;
  final bool pushEnabled;
  final bool marketingEnabled;
  final int? autoTipBasisPoints;
  factory Preferences.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Preferences", json);
    return Preferences(
    language: json["language"] as String,
    pushEnabled: json["pushEnabled"] as bool,
    marketingEnabled: json["marketingEnabled"] as bool,
    autoTipBasisPoints: json["autoTipBasisPoints"] == null ? null : json["autoTipBasisPoints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "language": language,
    "pushEnabled": pushEnabled,
    "marketingEnabled": marketingEnabled,
    if (autoTipBasisPoints != null) "autoTipBasisPoints": autoTipBasisPoints!,
  };
    WireValidator.requireValid("Preferences", json);
    return json;
  }
}

final class Reason {
  const Reason({required this.reasonCode, this.notes});
  final String reasonCode;
  final String? notes;
  factory Reason.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Reason", json);
    return Reason(
    reasonCode: json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "reasonCode": reasonCode,
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("Reason", json);
    return json;
  }
}

final class DeletionReceipt {
  const DeletionReceipt({required this.requestId, required this.status, required this.requestedAt});
  final String requestId;
  final String status;
  final DateTime requestedAt;
  factory DeletionReceipt.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DeletionReceipt", json);
    return DeletionReceipt(
    requestId: json["requestId"] as String,
    status: json["status"] as String,
    requestedAt: DateTime.parse(json["requestedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "requestId": requestId,
    "status": status,
    "requestedAt": requestedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("DeletionReceipt", json);
    return json;
  }
}

final class Vehicle {
  const Vehicle({required this.id, required this.captainId, required this.categoryId, required this.make, required this.model, required this.plate, required this.color, required this.seats, required this.status, required this.version, required this.manufactureYear});
  final String id;
  final String captainId;
  final String categoryId;
  final String make;
  final String model;
  final String plate;
  final String color;
  final int seats;
  final String status;
  final int version;
  final int manufactureYear;
  factory Vehicle.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Vehicle", json);
    return Vehicle(
    id: json["id"] as String,
    captainId: json["captainId"] as String,
    categoryId: json["categoryId"] as String,
    make: json["make"] as String,
    model: json["model"] as String,
    plate: json["plate"] as String,
    color: json["color"] as String,
    seats: json["seats"] as int,
    status: json["status"] as String,
    version: json["version"] as int,
    manufactureYear: json["manufactureYear"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "captainId": captainId,
    "categoryId": categoryId,
    "make": make,
    "model": model,
    "plate": plate,
    "color": color,
    "seats": seats,
    "status": status,
    "version": version,
    "manufactureYear": manufactureYear,
  };
    WireValidator.requireValid("Vehicle", json);
    return json;
  }
}

final class VehicleInput {
  const VehicleInput({required this.categoryId, required this.make, required this.model, required this.plate, required this.color, required this.seats, required this.manufactureYear});
  final String categoryId;
  final String make;
  final String model;
  final String plate;
  final String color;
  final int seats;
  final int manufactureYear;
  factory VehicleInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleInput", json);
    return VehicleInput(
    categoryId: json["categoryId"] as String,
    make: json["make"] as String,
    model: json["model"] as String,
    plate: json["plate"] as String,
    color: json["color"] as String,
    seats: json["seats"] as int,
    manufactureYear: json["manufactureYear"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "categoryId": categoryId,
    "make": make,
    "model": model,
    "plate": plate,
    "color": color,
    "seats": seats,
    "manufactureYear": manufactureYear,
  };
    WireValidator.requireValid("VehicleInput", json);
    return json;
  }
}

final class VehicleCategory {
  const VehicleCategory({required this.id, required this.name, required this.seats, required this.enabled, required this.version, this.vehicleRequirements});
  final String id;
  final String name;
  final int seats;
  final bool enabled;
  final int version;
  final String? vehicleRequirements;
  factory VehicleCategory.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleCategory", json);
    return VehicleCategory(
    id: json["id"] as String,
    name: json["name"] as String,
    seats: json["seats"] as int,
    enabled: json["enabled"] as bool,
    version: json["version"] as int,
    vehicleRequirements: json["vehicleRequirements"] == null ? null : json["vehicleRequirements"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "name": name,
    "seats": seats,
    "enabled": enabled,
    "version": version,
    if (vehicleRequirements != null) "vehicleRequirements": vehicleRequirements!,
  };
    WireValidator.requireValid("VehicleCategory", json);
    return json;
  }
}

final class Document {
  const Document({required this.id, required this.kind, required this.status, this.expiresAt, this.rejectionReason, this.file, this.reuploadInstructions});
  final String id;
  final String kind;
  final String status;
  final DateTime? expiresAt;
  final String? rejectionReason;
  final Attachment? file;
  final String? reuploadInstructions;
  factory Document.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Document", json);
    return Document(
    id: json["id"] as String,
    kind: json["kind"] as String,
    status: json["status"] as String,
    expiresAt: json["expiresAt"] == null ? null : DateTime.parse(json["expiresAt"] as String),
    rejectionReason: json["rejectionReason"] == null ? null : json["rejectionReason"] as String,
    file: json["file"] == null ? null : Attachment.fromJson(json["file"] as Map<String, dynamic>),
    reuploadInstructions: json["reuploadInstructions"] == null ? null : json["reuploadInstructions"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "kind": kind,
    "status": status,
    if (expiresAt != null) "expiresAt": expiresAt!.toUtc().toIso8601String(),
    if (rejectionReason != null) "rejectionReason": rejectionReason!,
    if (file != null) "file": file!.toJson(),
    if (reuploadInstructions != null) "reuploadInstructions": reuploadInstructions!,
  };
    WireValidator.requireValid("Document", json);
    return json;
  }
}

final class UploadTicket {
  const UploadTicket({required this.uploadId, required this.uploadUrl, required this.expiresAt, required this.method, required this.contentType, required this.requiredHeaders});
  final String uploadId;
  final String uploadUrl;
  final DateTime expiresAt;
  final String method;
  final String contentType;
  final List<UploadHeader> requiredHeaders;
  factory UploadTicket.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("UploadTicket", json);
    return UploadTicket(
    uploadId: json["uploadId"] as String,
    uploadUrl: json["uploadUrl"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    method: json["method"] as String,
    contentType: json["contentType"] as String,
    requiredHeaders: (json["requiredHeaders"] as List<dynamic>).map((e) => UploadHeader.fromJson(e as Map<String, dynamic>)).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "uploadId": uploadId,
    "uploadUrl": uploadUrl,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "method": method,
    "contentType": contentType,
    "requiredHeaders": requiredHeaders.map((e) => e.toJson()).toList(growable: false),
  };
    WireValidator.requireValid("UploadTicket", json);
    return json;
  }
}

final class DocumentInput {
  const DocumentInput({required this.kind, required this.uploadId, this.expiresAt});
  final String kind;
  final String uploadId;
  final DateTime? expiresAt;
  factory DocumentInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DocumentInput", json);
    return DocumentInput(
    kind: json["kind"] as String,
    uploadId: json["uploadId"] as String,
    expiresAt: json["expiresAt"] == null ? null : DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "kind": kind,
    "uploadId": uploadId,
    if (expiresAt != null) "expiresAt": expiresAt!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("DocumentInput", json);
    return json;
  }
}

final class Captain {
  const Captain({required this.id, required this.fullName, required this.phone, required this.status, required this.availability, this.vehicle, this.rating, required this.version, this.cityId, this.referenceNumber});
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
  };
    WireValidator.requireValid("Captain", json);
    return json;
  }
}

final class Availability {
  const Availability({required this.state, this.homeDestination, this.breakUntil, this.homewardUntil, this.resumeMode});
  final String state;
  final GeoPoint? homeDestination;
  final DateTime? breakUntil;
  final DateTime? homewardUntil;
  final String? resumeMode;
  factory Availability.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Availability", json);
    return Availability(
    state: json["state"] as String,
    homeDestination: json["homeDestination"] == null ? null : GeoPoint.fromJson(json["homeDestination"] as Map<String, dynamic>),
    breakUntil: json["breakUntil"] == null ? null : DateTime.parse(json["breakUntil"] as String),
    homewardUntil: json["homewardUntil"] == null ? null : DateTime.parse(json["homewardUntil"] as String),
    resumeMode: json["resumeMode"] == null ? null : json["resumeMode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "state": state,
    if (homeDestination != null) "homeDestination": homeDestination!.toJson(),
    if (breakUntil != null) "breakUntil": breakUntil!.toUtc().toIso8601String(),
    if (homewardUntil != null) "homewardUntil": homewardUntil!.toUtc().toIso8601String(),
    if (resumeMode != null) "resumeMode": resumeMode!,
  };
    WireValidator.requireValid("Availability", json);
    return json;
  }
}

final class ZoneInput {
  const ZoneInput({required this.name, required this.polygon, required this.enabled, required this.cityId, required this.priceMultiplierBasisPoints});
  final String name;
  final List<GeoPoint> polygon;
  final bool enabled;
  final String cityId;
  final int priceMultiplierBasisPoints;
  factory ZoneInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZoneInput", json);
    return ZoneInput(
    name: json["name"] as String,
    polygon: (json["polygon"] as List<dynamic>).map((e) => GeoPoint.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    enabled: json["enabled"] as bool,
    cityId: json["cityId"] as String,
    priceMultiplierBasisPoints: json["priceMultiplierBasisPoints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "name": name,
    "polygon": polygon.map((e) => e.toJson()).toList(growable: false),
    "enabled": enabled,
    "cityId": cityId,
    "priceMultiplierBasisPoints": priceMultiplierBasisPoints,
  };
    WireValidator.requireValid("ZoneInput", json);
    return json;
  }
}

final class Zone {
  const Zone({required this.id, required this.name, required this.polygon, required this.enabled, required this.version, required this.cityId, required this.priceMultiplierBasisPoints, this.demand});
  final String id;
  final String name;
  final List<GeoPoint> polygon;
  final bool enabled;
  final int version;
  final String cityId;
  final int priceMultiplierBasisPoints;
  final String? demand;
  factory Zone.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Zone", json);
    return Zone(
    id: json["id"] as String,
    name: json["name"] as String,
    polygon: (json["polygon"] as List<dynamic>).map((e) => GeoPoint.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    enabled: json["enabled"] as bool,
    version: json["version"] as int,
    cityId: json["cityId"] as String,
    priceMultiplierBasisPoints: json["priceMultiplierBasisPoints"] as int,
    demand: json["demand"] == null ? null : json["demand"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "name": name,
    "polygon": polygon.map((e) => e.toJson()).toList(growable: false),
    "enabled": enabled,
    "version": version,
    "cityId": cityId,
    "priceMultiplierBasisPoints": priceMultiplierBasisPoints,
    if (demand != null) "demand": demand!,
  };
    WireValidator.requireValid("Zone", json);
    return json;
  }
}

final class FareRequest {
  const FareRequest({required this.pickup, required this.destination, this.categoryId, this.couponCode});
  final Address pickup;
  final Address destination;
  final String? categoryId;
  final String? couponCode;
  factory FareRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FareRequest", json);
    return FareRequest(
    pickup: Address.fromJson(json["pickup"] as Map<String, dynamic>),
    destination: Address.fromJson(json["destination"] as Map<String, dynamic>),
    categoryId: json["categoryId"] == null ? null : json["categoryId"] as String,
    couponCode: json["couponCode"] == null ? null : json["couponCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "pickup": pickup.toJson(),
    "destination": destination.toJson(),
    if (categoryId != null) "categoryId": categoryId!,
    if (couponCode != null) "couponCode": couponCode!,
  };
    WireValidator.requireValid("FareRequest", json);
    return json;
  }
}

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

final class PricingRule {
  const PricingRule({required this.id, required this.zoneId, required this.categoryId, required this.baseFare, required this.perKm, required this.perMinute, required this.minimumFare, required this.commissionBasisPoints, required this.enabled, required this.version, required this.waitingPerMinute, required this.peakMultiplierBasisPoints, required this.effectiveFrom});
  final String id;
  final String zoneId;
  final String categoryId;
  final Money baseFare;
  final Money perKm;
  final Money perMinute;
  final Money minimumFare;
  final int commissionBasisPoints;
  final bool enabled;
  final int version;
  final Money waitingPerMinute;
  final int peakMultiplierBasisPoints;
  final DateTime effectiveFrom;
  factory PricingRule.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PricingRule", json);
    return PricingRule(
    id: json["id"] as String,
    zoneId: json["zoneId"] as String,
    categoryId: json["categoryId"] as String,
    baseFare: Money.fromJson(json["baseFare"] as Map<String, dynamic>),
    perKm: Money.fromJson(json["perKm"] as Map<String, dynamic>),
    perMinute: Money.fromJson(json["perMinute"] as Map<String, dynamic>),
    minimumFare: Money.fromJson(json["minimumFare"] as Map<String, dynamic>),
    commissionBasisPoints: json["commissionBasisPoints"] as int,
    enabled: json["enabled"] as bool,
    version: json["version"] as int,
    waitingPerMinute: Money.fromJson(json["waitingPerMinute"] as Map<String, dynamic>),
    peakMultiplierBasisPoints: json["peakMultiplierBasisPoints"] as int,
    effectiveFrom: DateTime.parse(json["effectiveFrom"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "zoneId": zoneId,
    "categoryId": categoryId,
    "baseFare": baseFare.toJson(),
    "perKm": perKm.toJson(),
    "perMinute": perMinute.toJson(),
    "minimumFare": minimumFare.toJson(),
    "commissionBasisPoints": commissionBasisPoints,
    "enabled": enabled,
    "version": version,
    "waitingPerMinute": waitingPerMinute.toJson(),
    "peakMultiplierBasisPoints": peakMultiplierBasisPoints,
    "effectiveFrom": effectiveFrom.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("PricingRule", json);
    return json;
  }
}

final class DispatchRule {
  const DispatchRule({required this.id, required this.radiusMeters, required this.offerTimeoutSeconds, required this.maxAttempts, required this.version, required this.etaWeightBasisPoints, required this.distanceWeightBasisPoints, required this.ratingWeightBasisPoints, required this.fairnessWeightBasisPoints});
  final String id;
  final int radiusMeters;
  final int offerTimeoutSeconds;
  final int maxAttempts;
  final int version;
  final int etaWeightBasisPoints;
  final int distanceWeightBasisPoints;
  final int ratingWeightBasisPoints;
  final int fairnessWeightBasisPoints;
  factory DispatchRule.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DispatchRule", json);
    return DispatchRule(
    id: json["id"] as String,
    radiusMeters: json["radiusMeters"] as int,
    offerTimeoutSeconds: json["offerTimeoutSeconds"] as int,
    maxAttempts: json["maxAttempts"] as int,
    version: json["version"] as int,
    etaWeightBasisPoints: json["etaWeightBasisPoints"] as int,
    distanceWeightBasisPoints: json["distanceWeightBasisPoints"] as int,
    ratingWeightBasisPoints: json["ratingWeightBasisPoints"] as int,
    fairnessWeightBasisPoints: json["fairnessWeightBasisPoints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "radiusMeters": radiusMeters,
    "offerTimeoutSeconds": offerTimeoutSeconds,
    "maxAttempts": maxAttempts,
    "version": version,
    "etaWeightBasisPoints": etaWeightBasisPoints,
    "distanceWeightBasisPoints": distanceWeightBasisPoints,
    "ratingWeightBasisPoints": ratingWeightBasisPoints,
    "fairnessWeightBasisPoints": fairnessWeightBasisPoints,
  };
    WireValidator.requireValid("DispatchRule", json);
    return json;
  }
}

final class BookingRequest {
  const BookingRequest({required this.quoteId, required this.paymentMethodId, required this.pickup, required this.destination, this.couponCode});
  final String quoteId;
  final String paymentMethodId;
  final Address pickup;
  final Address destination;
  final String? couponCode;
  factory BookingRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("BookingRequest", json);
    return BookingRequest(
    quoteId: json["quoteId"] as String,
    paymentMethodId: json["paymentMethodId"] as String,
    pickup: Address.fromJson(json["pickup"] as Map<String, dynamic>),
    destination: Address.fromJson(json["destination"] as Map<String, dynamic>),
    couponCode: json["couponCode"] == null ? null : json["couponCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "quoteId": quoteId,
    "paymentMethodId": paymentMethodId,
    "pickup": pickup.toJson(),
    "destination": destination.toJson(),
    if (couponCode != null) "couponCode": couponCode!,
  };
    WireValidator.requireValid("BookingRequest", json);
    return json;
  }
}

final class TripParty {
  const TripParty({required this.id, required this.displayName, this.rating});
  final String id;
  final String displayName;
  final double? rating;
  factory TripParty.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripParty", json);
    return TripParty(
    id: json["id"] as String,
    displayName: json["displayName"] as String,
    rating: json["rating"] == null ? null : (json["rating"] as num).toDouble(),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "displayName": displayName,
    if (rating != null) "rating": rating!,
  };
    WireValidator.requireValid("TripParty", json);
    return json;
  }
}

final class TripVehicle {
  const TripVehicle({required this.make, required this.model, required this.color, required this.plate, required this.categoryName, required this.seats});
  final String make;
  final String model;
  final String color;
  final String plate;
  final String categoryName;
  final int seats;
  factory TripVehicle.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripVehicle", json);
    return TripVehicle(
    make: json["make"] as String,
    model: json["model"] as String,
    color: json["color"] as String,
    plate: json["plate"] as String,
    categoryName: json["categoryName"] as String,
    seats: json["seats"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "make": make,
    "model": model,
    "color": color,
    "plate": plate,
    "categoryName": categoryName,
    "seats": seats,
  };
    WireValidator.requireValid("TripVehicle", json);
    return json;
  }
}

final class TripStatusEvent {
  const TripStatusEvent({required this.status, required this.occurredAt, this.eventKind});
  final String status;
  final DateTime occurredAt;
  final String? eventKind;
  factory TripStatusEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripStatusEvent", json);
    return TripStatusEvent(
    status: json["status"] as String,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
    eventKind: json["eventKind"] == null ? null : json["eventKind"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "status": status,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
    if (eventKind != null) "eventKind": eventKind!,
  };
    WireValidator.requireValid("TripStatusEvent", json);
    return json;
  }
}

final class Trip {
  const Trip({required this.id, required this.referenceNumber, required this.riderId, this.captainId, required this.rider, this.captain, this.vehicle, this.pickupEtaSeconds, this.dropoffEtaSeconds, required this.paymentMethod, required this.timeline, required this.bookedAt, this.completedAt, required this.status, required this.pickup, required this.destination, required this.quote, this.finalFare, required this.paymentStatus, required this.version, required this.updatedAt, this.actualDistanceMeters, this.actualDurationSeconds, this.arrivedAt, this.startedAt, this.waitStartedAt, this.cancellationReasonCode, this.pickupDistanceMeters, this.remainingDistanceMeters});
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
  };
    WireValidator.requireValid("Trip", json);
    return json;
  }
}

final class TripAction {
  const TripAction({required this.action, this.reasonCode, this.startCode, this.captainId, this.cancellationQuoteId});
  final String action;
  final String? reasonCode;
  final String? startCode;
  final String? captainId;
  final String? cancellationQuoteId;
  factory TripAction.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripAction", json);
    return TripAction(
    action: json["action"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    startCode: json["startCode"] == null ? null : json["startCode"] as String,
    captainId: json["captainId"] == null ? null : json["captainId"] as String,
    cancellationQuoteId: json["cancellationQuoteId"] == null ? null : json["cancellationQuoteId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "action": action,
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (startCode != null) "startCode": startCode!,
    if (captainId != null) "captainId": captainId!,
    if (cancellationQuoteId != null) "cancellationQuoteId": cancellationQuoteId!,
  };
    WireValidator.requireValid("TripAction", json);
    return json;
  }
}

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

final class TripRating {
  const TripRating({required this.score, this.comment, this.tipBasisPoints});
  final int score;
  final String? comment;
  final int? tipBasisPoints;
  factory TripRating.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripRating", json);
    return TripRating(
    score: json["score"] as int,
    comment: json["comment"] == null ? null : json["comment"] as String,
    tipBasisPoints: json["tipBasisPoints"] == null ? null : json["tipBasisPoints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "score": score,
    if (comment != null) "comment": comment!,
    if (tipBasisPoints != null) "tipBasisPoints": tipBasisPoints!,
  };
    WireValidator.requireValid("TripRating", json);
    return json;
  }
}

final class TripReceipt {
  const TripReceipt({required this.tripId, required this.receiptNumber, required this.fare, required this.waitingFee, required this.tip, required this.discount, required this.paid, required this.paymentMethod, required this.issuedAt});
  final String tripId;
  final String receiptNumber;
  final Money fare;
  final Money waitingFee;
  final Money tip;
  final Money discount;
  final Money paid;
  final PaymentMethod paymentMethod;
  final DateTime issuedAt;
  factory TripReceipt.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripReceipt", json);
    return TripReceipt(
    tripId: json["tripId"] as String,
    receiptNumber: json["receiptNumber"] as String,
    fare: Money.fromJson(json["fare"] as Map<String, dynamic>),
    waitingFee: Money.fromJson(json["waitingFee"] as Map<String, dynamic>),
    tip: Money.fromJson(json["tip"] as Map<String, dynamic>),
    discount: Money.fromJson(json["discount"] as Map<String, dynamic>),
    paid: Money.fromJson(json["paid"] as Map<String, dynamic>),
    paymentMethod: PaymentMethod.fromJson(json["paymentMethod"] as Map<String, dynamic>),
    issuedAt: DateTime.parse(json["issuedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "receiptNumber": receiptNumber,
    "fare": fare.toJson(),
    "waitingFee": waitingFee.toJson(),
    "tip": tip.toJson(),
    "discount": discount.toJson(),
    "paid": paid.toJson(),
    "paymentMethod": paymentMethod.toJson(),
    "issuedAt": issuedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("TripReceipt", json);
    return json;
  }
}

final class ShareLink {
  const ShareLink({required this.url, required this.expiresAt});
  final String url;
  final DateTime expiresAt;
  factory ShareLink.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ShareLink", json);
    return ShareLink(
    url: json["url"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "url": url,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ShareLink", json);
    return json;
  }
}

final class IncidentInput {
  const IncidentInput({this.tripId, required this.category, required this.description, this.location, this.attachmentIds});
  final String? tripId;
  final String category;
  final String description;
  final GeoPoint? location;
  final List<String>? attachmentIds;
  factory IncidentInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("IncidentInput", json);
    return IncidentInput(
    tripId: json["tripId"] == null ? null : json["tripId"] as String,
    category: json["category"] as String,
    description: json["description"] as String,
    location: json["location"] == null ? null : GeoPoint.fromJson(json["location"] as Map<String, dynamic>),
    attachmentIds: json["attachmentIds"] == null ? null : (json["attachmentIds"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    if (tripId != null) "tripId": tripId!,
    "category": category,
    "description": description,
    if (location != null) "location": location!.toJson(),
    if (attachmentIds != null) "attachmentIds": attachmentIds!.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("IncidentInput", json);
    return json;
  }
}

final class Incident {
  const Incident({required this.id, this.tripId, required this.status, required this.category, required this.createdAt, required this.version, required this.referenceNumber, this.assignedStaffId, required this.updatedAt, this.tripReference, this.assignedStaffName});
  final String id;
  final String? tripId;
  final String status;
  final String category;
  final DateTime createdAt;
  final int version;
  final String referenceNumber;
  final String? assignedStaffId;
  final DateTime updatedAt;
  final String? tripReference;
  final String? assignedStaffName;
  factory Incident.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Incident", json);
    return Incident(
    id: json["id"] as String,
    tripId: json["tripId"] == null ? null : json["tripId"] as String,
    status: json["status"] as String,
    category: json["category"] as String,
    createdAt: DateTime.parse(json["createdAt"] as String),
    version: json["version"] as int,
    referenceNumber: json["referenceNumber"] as String,
    assignedStaffId: json["assignedStaffId"] == null ? null : json["assignedStaffId"] as String,
    updatedAt: DateTime.parse(json["updatedAt"] as String),
    tripReference: json["tripReference"] == null ? null : json["tripReference"] as String,
    assignedStaffName: json["assignedStaffName"] == null ? null : json["assignedStaffName"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    if (tripId != null) "tripId": tripId!,
    "status": status,
    "category": category,
    "createdAt": createdAt.toUtc().toIso8601String(),
    "version": version,
    "referenceNumber": referenceNumber,
    if (assignedStaffId != null) "assignedStaffId": assignedStaffId!,
    "updatedAt": updatedAt.toUtc().toIso8601String(),
    if (tripReference != null) "tripReference": tripReference!,
    if (assignedStaffName != null) "assignedStaffName": assignedStaffName!,
  };
    WireValidator.requireValid("Incident", json);
    return json;
  }
}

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

final class LedgerEntry {
  const LedgerEntry({required this.id, required this.amount, required this.direction, required this.kind, required this.referenceId, required this.occurredAt, this.referenceNumber, this.description});
  final String id;
  final Money amount;
  final String direction;
  final String kind;
  final String referenceId;
  final DateTime occurredAt;
  final String? referenceNumber;
  final String? description;
  factory LedgerEntry.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("LedgerEntry", json);
    return LedgerEntry(
    id: json["id"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    direction: json["direction"] as String,
    kind: json["kind"] as String,
    referenceId: json["referenceId"] as String,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
    referenceNumber: json["referenceNumber"] == null ? null : json["referenceNumber"] as String,
    description: json["description"] == null ? null : json["description"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "amount": amount.toJson(),
    "direction": direction,
    "kind": kind,
    "referenceId": referenceId,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
    if (referenceNumber != null) "referenceNumber": referenceNumber!,
    if (description != null) "description": description!,
  };
    WireValidator.requireValid("LedgerEntry", json);
    return json;
  }
}

final class TopUpRequest {
  const TopUpRequest({required this.quoteId});
  final String quoteId;
  factory TopUpRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TopUpRequest", json);
    return TopUpRequest(
    quoteId: json["quoteId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "quoteId": quoteId,
  };
    WireValidator.requireValid("TopUpRequest", json);
    return json;
  }
}

final class TransferRequest {
  const TransferRequest({required this.quoteId});
  final String quoteId;
  factory TransferRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TransferRequest", json);
    return TransferRequest(
    quoteId: json["quoteId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "quoteId": quoteId,
  };
    WireValidator.requireValid("TransferRequest", json);
    return json;
  }
}

final class TransferReceipt {
  const TransferReceipt({required this.id, required this.amount, required this.status, required this.createdAt});
  final String id;
  final Money amount;
  final String status;
  final DateTime createdAt;
  factory TransferReceipt.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TransferReceipt", json);
    return TransferReceipt(
    id: json["id"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    status: json["status"] as String,
    createdAt: DateTime.parse(json["createdAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "amount": amount.toJson(),
    "status": status,
    "createdAt": createdAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("TransferReceipt", json);
    return json;
  }
}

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

final class PaymentIntent {
  const PaymentIntent({required this.id, required this.reference, required this.amount, required this.status, this.checkoutUrl, this.failureCode, required this.updatedAt, required this.version, this.fee, this.total, this.providerName});
  final String id;
  final String reference;
  final Money amount;
  final String status;
  final String? checkoutUrl;
  final String? failureCode;
  final DateTime updatedAt;
  final int version;
  final Money? fee;
  final Money? total;
  final String? providerName;
  factory PaymentIntent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentIntent", json);
    return PaymentIntent(
    id: json["id"] as String,
    reference: json["reference"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    status: json["status"] as String,
    checkoutUrl: json["checkoutUrl"] == null ? null : json["checkoutUrl"] as String,
    failureCode: json["failureCode"] == null ? null : json["failureCode"] as String,
    updatedAt: DateTime.parse(json["updatedAt"] as String),
    version: json["version"] as int,
    fee: json["fee"] == null ? null : Money.fromJson(json["fee"] as Map<String, dynamic>),
    total: json["total"] == null ? null : Money.fromJson(json["total"] as Map<String, dynamic>),
    providerName: json["providerName"] == null ? null : json["providerName"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "reference": reference,
    "amount": amount.toJson(),
    "status": status,
    if (checkoutUrl != null) "checkoutUrl": checkoutUrl!,
    if (failureCode != null) "failureCode": failureCode!,
    "updatedAt": updatedAt.toUtc().toIso8601String(),
    "version": version,
    if (fee != null) "fee": fee!.toJson(),
    if (total != null) "total": total!.toJson(),
    if (providerName != null) "providerName": providerName!,
  };
    WireValidator.requireValid("PaymentIntent", json);
    return json;
  }
}

final class PaymentRequest {
  const PaymentRequest({required this.tripId, required this.paymentMethodId, required this.amount});
  final String tripId;
  final String paymentMethodId;
  final Money amount;
  factory PaymentRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentRequest", json);
    return PaymentRequest(
    tripId: json["tripId"] as String,
    paymentMethodId: json["paymentMethodId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "paymentMethodId": paymentMethodId,
    "amount": amount.toJson(),
  };
    WireValidator.requireValid("PaymentRequest", json);
    return json;
  }
}

final class TipRequest {
  const TipRequest({required this.tripId, required this.amount});
  final String tripId;
  final Money amount;
  factory TipRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TipRequest", json);
    return TipRequest(
    tripId: json["tripId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "amount": amount.toJson(),
  };
    WireValidator.requireValid("TipRequest", json);
    return json;
  }
}

final class RefundRequest {
  const RefundRequest({required this.paymentId, required this.amount, required this.reasonCode, required this.refundMethod});
  final String paymentId;
  final Money amount;
  final String reasonCode;
  final String refundMethod;
  factory RefundRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RefundRequest", json);
    return RefundRequest(
    paymentId: json["paymentId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    reasonCode: json["reasonCode"] as String,
    refundMethod: json["refundMethod"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "paymentId": paymentId,
    "amount": amount.toJson(),
    "reasonCode": reasonCode,
    "refundMethod": refundMethod,
  };
    WireValidator.requireValid("RefundRequest", json);
    return json;
  }
}

final class Refund {
  const Refund({required this.id, required this.paymentId, required this.amount, required this.status, required this.version, required this.referenceNumber, required this.reasonCode});
  final String id;
  final String paymentId;
  final Money amount;
  final String status;
  final int version;
  final String referenceNumber;
  final String reasonCode;
  factory Refund.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Refund", json);
    return Refund(
    id: json["id"] as String,
    paymentId: json["paymentId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    status: json["status"] as String,
    version: json["version"] as int,
    referenceNumber: json["referenceNumber"] as String,
    reasonCode: json["reasonCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "paymentId": paymentId,
    "amount": amount.toJson(),
    "status": status,
    "version": version,
    "referenceNumber": referenceNumber,
    "reasonCode": reasonCode,
  };
    WireValidator.requireValid("Refund", json);
    return json;
  }
}

final class DailyEarnings {
  const DailyEarnings({required this.day, required this.amount, required this.trips, required this.onlineMinutes});
  final String day;
  final Money amount;
  final int trips;
  final int onlineMinutes;
  factory DailyEarnings.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DailyEarnings", json);
    return DailyEarnings(
    day: json["day"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    trips: json["trips"] as int,
    onlineMinutes: json["onlineMinutes"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "day": day,
    "amount": amount.toJson(),
    "trips": trips,
    "onlineMinutes": onlineMinutes,
  };
    WireValidator.requireValid("DailyEarnings", json);
    return json;
  }
}

final class Earnings {
  const Earnings({required this.gross, required this.commission, required this.net, required this.trips, required this.onlineMinutes, this.netChangeBasisPoints, this.tripsChangeBasisPoints, required this.daily, required this.from, required this.to});
  final Money gross;
  final Money commission;
  final Money net;
  final int trips;
  final int onlineMinutes;
  final int? netChangeBasisPoints;
  final int? tripsChangeBasisPoints;
  final List<DailyEarnings> daily;
  final DateTime from;
  final DateTime to;
  factory Earnings.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Earnings", json);
    return Earnings(
    gross: Money.fromJson(json["gross"] as Map<String, dynamic>),
    commission: Money.fromJson(json["commission"] as Map<String, dynamic>),
    net: Money.fromJson(json["net"] as Map<String, dynamic>),
    trips: json["trips"] as int,
    onlineMinutes: json["onlineMinutes"] as int,
    netChangeBasisPoints: json["netChangeBasisPoints"] == null ? null : json["netChangeBasisPoints"] as int,
    tripsChangeBasisPoints: json["tripsChangeBasisPoints"] == null ? null : json["tripsChangeBasisPoints"] as int,
    daily: (json["daily"] as List<dynamic>).map((e) => DailyEarnings.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "gross": gross.toJson(),
    "commission": commission.toJson(),
    "net": net.toJson(),
    "trips": trips,
    "onlineMinutes": onlineMinutes,
    if (netChangeBasisPoints != null) "netChangeBasisPoints": netChangeBasisPoints!,
    if (tripsChangeBasisPoints != null) "tripsChangeBasisPoints": tripsChangeBasisPoints!,
    "daily": daily.map((e) => e.toJson()).toList(growable: false),
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("Earnings", json);
    return json;
  }
}

final class CaptainPerformance {
  const CaptainPerformance({required this.rating, required this.acceptanceBasisPoints, required this.cancellationBasisPoints, required this.completionBasisPoints, this.acceptanceChangeBasisPoints, this.cancellationChangeBasisPoints, required this.daily, required this.from, required this.to});
  final double rating;
  final int acceptanceBasisPoints;
  final int cancellationBasisPoints;
  final int completionBasisPoints;
  final int? acceptanceChangeBasisPoints;
  final int? cancellationChangeBasisPoints;
  final List<Metric> daily;
  final DateTime from;
  final DateTime to;
  factory CaptainPerformance.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainPerformance", json);
    return CaptainPerformance(
    rating: (json["rating"] as num).toDouble(),
    acceptanceBasisPoints: json["acceptanceBasisPoints"] as int,
    cancellationBasisPoints: json["cancellationBasisPoints"] as int,
    completionBasisPoints: json["completionBasisPoints"] as int,
    acceptanceChangeBasisPoints: json["acceptanceChangeBasisPoints"] == null ? null : json["acceptanceChangeBasisPoints"] as int,
    cancellationChangeBasisPoints: json["cancellationChangeBasisPoints"] == null ? null : json["cancellationChangeBasisPoints"] as int,
    daily: (json["daily"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "rating": rating,
    "acceptanceBasisPoints": acceptanceBasisPoints,
    "cancellationBasisPoints": cancellationBasisPoints,
    "completionBasisPoints": completionBasisPoints,
    if (acceptanceChangeBasisPoints != null) "acceptanceChangeBasisPoints": acceptanceChangeBasisPoints!,
    if (cancellationChangeBasisPoints != null) "cancellationChangeBasisPoints": cancellationChangeBasisPoints!,
    "daily": daily.map((e) => e.toJson()).toList(growable: false),
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("CaptainPerformance", json);
    return json;
  }
}

final class ReceivedRating {
  const ReceivedRating({required this.id, required this.tripId, required this.score, this.comment, required this.createdAt});
  final String id;
  final String tripId;
  final int score;
  final String? comment;
  final DateTime createdAt;
  factory ReceivedRating.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReceivedRating", json);
    return ReceivedRating(
    id: json["id"] as String,
    tripId: json["tripId"] as String,
    score: json["score"] as int,
    comment: json["comment"] == null ? null : json["comment"] as String,
    createdAt: DateTime.parse(json["createdAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "tripId": tripId,
    "score": score,
    if (comment != null) "comment": comment!,
    "createdAt": createdAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ReceivedRating", json);
    return json;
  }
}

final class WithdrawalRequest {
  const WithdrawalRequest({required this.amount, required this.payoutMethodId});
  final Money amount;
  final String payoutMethodId;
  factory WithdrawalRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("WithdrawalRequest", json);
    return WithdrawalRequest(
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    payoutMethodId: json["payoutMethodId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "amount": amount.toJson(),
    "payoutMethodId": payoutMethodId,
  };
    WireValidator.requireValid("WithdrawalRequest", json);
    return json;
  }
}

final class Withdrawal {
  const Withdrawal({required this.id, required this.amount, required this.status, this.reasonCode, required this.version, required this.referenceNumber});
  final String id;
  final Money amount;
  final String status;
  final String? reasonCode;
  final int version;
  final String referenceNumber;
  factory Withdrawal.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Withdrawal", json);
    return Withdrawal(
    id: json["id"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    status: json["status"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    version: json["version"] as int,
    referenceNumber: json["referenceNumber"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "amount": amount.toJson(),
    "status": status,
    if (reasonCode != null) "reasonCode": reasonCode!,
    "version": version,
    "referenceNumber": referenceNumber,
  };
    WireValidator.requireValid("Withdrawal", json);
    return json;
  }
}

final class Settlement {
  const Settlement({required this.id, required this.captainId, required this.gross, required this.commission, required this.net, required this.status, required this.version, required this.cashCollected, required this.periodFrom, required this.periodTo, required this.referenceNumber});
  final String id;
  final String captainId;
  final Money gross;
  final Money commission;
  final Money net;
  final String status;
  final int version;
  final Money cashCollected;
  final DateTime periodFrom;
  final DateTime periodTo;
  final String referenceNumber;
  factory Settlement.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Settlement", json);
    return Settlement(
    id: json["id"] as String,
    captainId: json["captainId"] as String,
    gross: Money.fromJson(json["gross"] as Map<String, dynamic>),
    commission: Money.fromJson(json["commission"] as Map<String, dynamic>),
    net: Money.fromJson(json["net"] as Map<String, dynamic>),
    status: json["status"] as String,
    version: json["version"] as int,
    cashCollected: Money.fromJson(json["cashCollected"] as Map<String, dynamic>),
    periodFrom: DateTime.parse(json["periodFrom"] as String),
    periodTo: DateTime.parse(json["periodTo"] as String),
    referenceNumber: json["referenceNumber"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "captainId": captainId,
    "gross": gross.toJson(),
    "commission": commission.toJson(),
    "net": net.toJson(),
    "status": status,
    "version": version,
    "cashCollected": cashCollected.toJson(),
    "periodFrom": periodFrom.toUtc().toIso8601String(),
    "periodTo": periodTo.toUtc().toIso8601String(),
    "referenceNumber": referenceNumber,
  };
    WireValidator.requireValid("Settlement", json);
    return json;
  }
}

final class Expense {
  const Expense({required this.id, required this.amount, required this.category, required this.incurredAt, this.notes});
  final String id;
  final Money amount;
  final String category;
  final DateTime incurredAt;
  final String? notes;
  factory Expense.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Expense", json);
    return Expense(
    id: json["id"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    category: json["category"] as String,
    incurredAt: DateTime.parse(json["incurredAt"] as String),
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "amount": amount.toJson(),
    "category": category,
    "incurredAt": incurredAt.toUtc().toIso8601String(),
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("Expense", json);
    return json;
  }
}

final class PromotionInput {
  const PromotionInput({required this.code, required this.title, this.discountBasisPoints, this.discountAmount, required this.validFrom, required this.validTo, required this.enabled, this.maximumDiscount, required this.discountKind, required this.eligibility});
  final String code;
  final String title;
  final int? discountBasisPoints;
  final Money? discountAmount;
  final DateTime validFrom;
  final DateTime validTo;
  final bool enabled;
  final Money? maximumDiscount;
  final String discountKind;
  final String eligibility;
  factory PromotionInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PromotionInput", json);
    return PromotionInput(
    code: json["code"] as String,
    title: json["title"] as String,
    discountBasisPoints: json["discountBasisPoints"] == null ? null : json["discountBasisPoints"] as int,
    discountAmount: json["discountAmount"] == null ? null : Money.fromJson(json["discountAmount"] as Map<String, dynamic>),
    validFrom: DateTime.parse(json["validFrom"] as String),
    validTo: DateTime.parse(json["validTo"] as String),
    enabled: json["enabled"] as bool,
    maximumDiscount: json["maximumDiscount"] == null ? null : Money.fromJson(json["maximumDiscount"] as Map<String, dynamic>),
    discountKind: json["discountKind"] as String,
    eligibility: json["eligibility"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "code": code,
    "title": title,
    if (discountBasisPoints != null) "discountBasisPoints": discountBasisPoints!,
    if (discountAmount != null) "discountAmount": discountAmount!.toJson(),
    "validFrom": validFrom.toUtc().toIso8601String(),
    "validTo": validTo.toUtc().toIso8601String(),
    "enabled": enabled,
    if (maximumDiscount != null) "maximumDiscount": maximumDiscount!.toJson(),
    "discountKind": discountKind,
    "eligibility": eligibility,
  };
    WireValidator.requireValid("PromotionInput", json);
    return json;
  }
}

final class Promotion {
  const Promotion({required this.id, required this.code, required this.title, this.discountBasisPoints, this.discountAmount, required this.validFrom, required this.validTo, required this.enabled, required this.version, this.maximumDiscount, required this.discountKind, required this.eligibility});
  final String id;
  final String code;
  final String title;
  final int? discountBasisPoints;
  final Money? discountAmount;
  final DateTime validFrom;
  final DateTime validTo;
  final bool enabled;
  final int version;
  final Money? maximumDiscount;
  final String discountKind;
  final String eligibility;
  factory Promotion.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Promotion", json);
    return Promotion(
    id: json["id"] as String,
    code: json["code"] as String,
    title: json["title"] as String,
    discountBasisPoints: json["discountBasisPoints"] == null ? null : json["discountBasisPoints"] as int,
    discountAmount: json["discountAmount"] == null ? null : Money.fromJson(json["discountAmount"] as Map<String, dynamic>),
    validFrom: DateTime.parse(json["validFrom"] as String),
    validTo: DateTime.parse(json["validTo"] as String),
    enabled: json["enabled"] as bool,
    version: json["version"] as int,
    maximumDiscount: json["maximumDiscount"] == null ? null : Money.fromJson(json["maximumDiscount"] as Map<String, dynamic>),
    discountKind: json["discountKind"] as String,
    eligibility: json["eligibility"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "code": code,
    "title": title,
    if (discountBasisPoints != null) "discountBasisPoints": discountBasisPoints!,
    if (discountAmount != null) "discountAmount": discountAmount!.toJson(),
    "validFrom": validFrom.toUtc().toIso8601String(),
    "validTo": validTo.toUtc().toIso8601String(),
    "enabled": enabled,
    "version": version,
    if (maximumDiscount != null) "maximumDiscount": maximumDiscount!.toJson(),
    "discountKind": discountKind,
    "eligibility": eligibility,
  };
    WireValidator.requireValid("Promotion", json);
    return json;
  }
}

final class CouponCheck {
  const CouponCheck({required this.code, this.quoteId});
  final String code;
  final String? quoteId;
  factory CouponCheck.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CouponCheck", json);
    return CouponCheck(
    code: json["code"] as String,
    quoteId: json["quoteId"] == null ? null : json["quoteId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "code": code,
    if (quoteId != null) "quoteId": quoteId!,
  };
    WireValidator.requireValid("CouponCheck", json);
    return json;
  }
}

final class CouponResult {
  const CouponResult({required this.eligible, this.discount, this.reasonCode});
  final bool eligible;
  final Money? discount;
  final String? reasonCode;
  factory CouponResult.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CouponResult", json);
    return CouponResult(
    eligible: json["eligible"] as bool,
    discount: json["discount"] == null ? null : Money.fromJson(json["discount"] as Map<String, dynamic>),
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "eligible": eligible,
    if (discount != null) "discount": discount!.toJson(),
    if (reasonCode != null) "reasonCode": reasonCode!,
  };
    WireValidator.requireValid("CouponResult", json);
    return json;
  }
}

final class Referral {
  const Referral({required this.code, required this.shareUrl});
  final String code;
  final String shareUrl;
  factory Referral.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Referral", json);
    return Referral(
    code: json["code"] as String,
    shareUrl: json["shareUrl"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "code": code,
    "shareUrl": shareUrl,
  };
    WireValidator.requireValid("Referral", json);
    return json;
  }
}

final class Incentive {
  const Incentive({required this.id, required this.title, required this.reward, required this.progress, required this.target, required this.expiresAt, this.tier});
  final String id;
  final String title;
  final Money reward;
  final int progress;
  final int target;
  final DateTime expiresAt;
  final String? tier;
  factory Incentive.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Incentive", json);
    return Incentive(
    id: json["id"] as String,
    title: json["title"] as String,
    reward: Money.fromJson(json["reward"] as Map<String, dynamic>),
    progress: json["progress"] as int,
    target: json["target"] as int,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    tier: json["tier"] == null ? null : json["tier"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "title": title,
    "reward": reward.toJson(),
    "progress": progress,
    "target": target,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    if (tier != null) "tier": tier!,
  };
    WireValidator.requireValid("Incentive", json);
    return json;
  }
}

final class Notice {
  const Notice({required this.id, required this.title, required this.body, required this.kind, this.readAt, required this.createdAt, this.resourceId, this.resourceKind});
  final String id;
  final String title;
  final String body;
  final String kind;
  final DateTime? readAt;
  final DateTime createdAt;
  final String? resourceId;
  final String? resourceKind;
  factory Notice.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Notice", json);
    return Notice(
    id: json["id"] as String,
    title: json["title"] as String,
    body: json["body"] as String,
    kind: json["kind"] as String,
    readAt: json["readAt"] == null ? null : DateTime.parse(json["readAt"] as String),
    createdAt: DateTime.parse(json["createdAt"] as String),
    resourceId: json["resourceId"] == null ? null : json["resourceId"] as String,
    resourceKind: json["resourceKind"] == null ? null : json["resourceKind"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "title": title,
    "body": body,
    "kind": kind,
    if (readAt != null) "readAt": readAt!.toUtc().toIso8601String(),
    "createdAt": createdAt.toUtc().toIso8601String(),
    if (resourceId != null) "resourceId": resourceId!,
    if (resourceKind != null) "resourceKind": resourceKind!,
  };
    WireValidator.requireValid("Notice", json);
    return json;
  }
}

final class NoticeInput {
  const NoticeInput({required this.title, required this.body, required this.audience, this.cityId, this.scheduledAt});
  final String title;
  final String body;
  final String audience;
  final String? cityId;
  final DateTime? scheduledAt;
  factory NoticeInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("NoticeInput", json);
    return NoticeInput(
    title: json["title"] as String,
    body: json["body"] as String,
    audience: json["audience"] as String,
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
    scheduledAt: json["scheduledAt"] == null ? null : DateTime.parse(json["scheduledAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "title": title,
    "body": body,
    "audience": audience,
    if (cityId != null) "cityId": cityId!,
    if (scheduledAt != null) "scheduledAt": scheduledAt!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("NoticeInput", json);
    return json;
  }
}

final class TicketInput {
  const TicketInput({required this.subject, required this.category, required this.message, this.tripId, this.attachmentIds});
  final String subject;
  final String category;
  final String message;
  final String? tripId;
  final List<String>? attachmentIds;
  factory TicketInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TicketInput", json);
    return TicketInput(
    subject: json["subject"] as String,
    category: json["category"] as String,
    message: json["message"] as String,
    tripId: json["tripId"] == null ? null : json["tripId"] as String,
    attachmentIds: json["attachmentIds"] == null ? null : (json["attachmentIds"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "subject": subject,
    "category": category,
    "message": message,
    if (tripId != null) "tripId": tripId!,
    if (attachmentIds != null) "attachmentIds": attachmentIds!.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("TicketInput", json);
    return json;
  }
}

final class TicketMessage {
  const TicketMessage({required this.id, required this.senderId, required this.body, required this.createdAt, this.attachments});
  final String id;
  final String senderId;
  final String body;
  final DateTime createdAt;
  final List<Attachment>? attachments;
  factory TicketMessage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TicketMessage", json);
    return TicketMessage(
    id: json["id"] as String,
    senderId: json["senderId"] as String,
    body: json["body"] as String,
    createdAt: DateTime.parse(json["createdAt"] as String),
    attachments: json["attachments"] == null ? null : (json["attachments"] as List<dynamic>).map((e) => Attachment.fromJson(e as Map<String, dynamic>)).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "senderId": senderId,
    "body": body,
    "createdAt": createdAt.toUtc().toIso8601String(),
    if (attachments != null) "attachments": attachments!.map((e) => e.toJson()).toList(growable: false),
  };
    WireValidator.requireValid("TicketMessage", json);
    return json;
  }
}

final class MessageInput {
  const MessageInput({required this.body, this.attachmentIds});
  final String body;
  final List<String>? attachmentIds;
  factory MessageInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("MessageInput", json);
    return MessageInput(
    body: json["body"] as String,
    attachmentIds: json["attachmentIds"] == null ? null : (json["attachmentIds"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "body": body,
    if (attachmentIds != null) "attachmentIds": attachmentIds!.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("MessageInput", json);
    return json;
  }
}

final class Ticket {
  const Ticket({required this.id, required this.subject, required this.status, required this.category, required this.messages, required this.version, required this.referenceNumber, this.assignedStaffId, this.tripId, this.priority, required this.createdAt, this.requesterDisplayName, this.assignedStaffName, this.tripReference});
  final String id;
  final String subject;
  final String status;
  final String category;
  final List<TicketMessage> messages;
  final int version;
  final String referenceNumber;
  final String? assignedStaffId;
  final String? tripId;
  final String? priority;
  final DateTime createdAt;
  final String? requesterDisplayName;
  final String? assignedStaffName;
  final String? tripReference;
  factory Ticket.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Ticket", json);
    return Ticket(
    id: json["id"] as String,
    subject: json["subject"] as String,
    status: json["status"] as String,
    category: json["category"] as String,
    messages: (json["messages"] as List<dynamic>).map((e) => TicketMessage.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    version: json["version"] as int,
    referenceNumber: json["referenceNumber"] as String,
    assignedStaffId: json["assignedStaffId"] == null ? null : json["assignedStaffId"] as String,
    tripId: json["tripId"] == null ? null : json["tripId"] as String,
    priority: json["priority"] == null ? null : json["priority"] as String,
    createdAt: DateTime.parse(json["createdAt"] as String),
    requesterDisplayName: json["requesterDisplayName"] == null ? null : json["requesterDisplayName"] as String,
    assignedStaffName: json["assignedStaffName"] == null ? null : json["assignedStaffName"] as String,
    tripReference: json["tripReference"] == null ? null : json["tripReference"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "subject": subject,
    "status": status,
    "category": category,
    "messages": messages.map((e) => e.toJson()).toList(growable: false),
    "version": version,
    "referenceNumber": referenceNumber,
    if (assignedStaffId != null) "assignedStaffId": assignedStaffId!,
    if (tripId != null) "tripId": tripId!,
    if (priority != null) "priority": priority!,
    "createdAt": createdAt.toUtc().toIso8601String(),
    if (requesterDisplayName != null) "requesterDisplayName": requesterDisplayName!,
    if (assignedStaffName != null) "assignedStaffName": assignedStaffName!,
    if (tripReference != null) "tripReference": tripReference!,
  };
    WireValidator.requireValid("Ticket", json);
    return json;
  }
}

final class Staff {
  const Staff({required this.id, required this.name, required this.username, required this.permissions, required this.active, required this.version, this.email, this.roleId, this.cityId});
  final String id;
  final String name;
  final String username;
  final List<String> permissions;
  final bool active;
  final int version;
  final String? email;
  final String? roleId;
  final String? cityId;
  factory Staff.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Staff", json);
    return Staff(
    id: json["id"] as String,
    name: json["name"] as String,
    username: json["username"] as String,
    permissions: (json["permissions"] as List<dynamic>).map((e) => e as String).toList(growable: false),
    active: json["active"] as bool,
    version: json["version"] as int,
    email: json["email"] == null ? null : json["email"] as String,
    roleId: json["roleId"] == null ? null : json["roleId"] as String,
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "name": name,
    "username": username,
    "permissions": permissions.map((e) => e).toList(growable: false),
    "active": active,
    "version": version,
    if (email != null) "email": email!,
    if (roleId != null) "roleId": roleId!,
    if (cityId != null) "cityId": cityId!,
  };
    WireValidator.requireValid("Staff", json);
    return json;
  }
}

final class StaffInput {
  const StaffInput({required this.name, required this.email, required this.roleId, required this.cityId});
  final String name;
  final String email;
  final String roleId;
  final String cityId;
  factory StaffInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffInput", json);
    return StaffInput(
    name: json["name"] as String,
    email: json["email"] as String,
    roleId: json["roleId"] as String,
    cityId: json["cityId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "name": name,
    "email": email,
    "roleId": roleId,
    "cityId": cityId,
  };
    WireValidator.requireValid("StaffInput", json);
    return json;
  }
}

final class Approval {
  const Approval({required this.id, required this.actionType, required this.resourceId, required this.requesterId, required this.status, required this.version, this.referenceNumber, this.amount, required this.commandDigest, required this.expiresAt, required this.resourceVersion});
  final String id;
  final String actionType;
  final String resourceId;
  final String requesterId;
  final String status;
  final int version;
  final String? referenceNumber;
  final Money? amount;
  final String commandDigest;
  final DateTime expiresAt;
  final int resourceVersion;
  factory Approval.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Approval", json);
    return Approval(
    id: json["id"] as String,
    actionType: json["actionType"] as String,
    resourceId: json["resourceId"] as String,
    requesterId: json["requesterId"] as String,
    status: json["status"] as String,
    version: json["version"] as int,
    referenceNumber: json["referenceNumber"] == null ? null : json["referenceNumber"] as String,
    amount: json["amount"] == null ? null : Money.fromJson(json["amount"] as Map<String, dynamic>),
    commandDigest: json["commandDigest"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    resourceVersion: json["resourceVersion"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "actionType": actionType,
    "resourceId": resourceId,
    "requesterId": requesterId,
    "status": status,
    "version": version,
    if (referenceNumber != null) "referenceNumber": referenceNumber!,
    if (amount != null) "amount": amount!.toJson(),
    "commandDigest": commandDigest,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "resourceVersion": resourceVersion,
  };
    WireValidator.requireValid("Approval", json);
    return json;
  }
}

final class Decision {
  const Decision({required this.decision, this.reasonCode, this.notes});
  final String decision;
  final String? reasonCode;
  final String? notes;
  factory Decision.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Decision", json);
    return Decision(
    decision: json["decision"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "decision": decision,
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("Decision", json);
    return json;
  }
}

final class Metric {
  const Metric({required this.key, required this.value, required this.unit});
  final String key;
  final double value;
  final String unit;
  factory Metric.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Metric", json);
    return Metric(
    key: json["key"] as String,
    value: (json["value"] as num).toDouble(),
    unit: json["unit"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "key": key,
    "value": value,
    "unit": unit,
  };
    WireValidator.requireValid("Metric", json);
    return json;
  }
}

final class Dashboard {
  const Dashboard({required this.metrics, required this.generatedAt});
  final List<Metric> metrics;
  final DateTime generatedAt;
  factory Dashboard.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Dashboard", json);
    return Dashboard(
    metrics: (json["metrics"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    generatedAt: DateTime.parse(json["generatedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "metrics": metrics.map((e) => e.toJson()).toList(growable: false),
    "generatedAt": generatedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("Dashboard", json);
    return json;
  }
}

final class ReportRequest {
  const ReportRequest({required this.kind, required this.from, required this.to, this.zoneId, this.status, this.cityId, this.categoryId, this.paymentMethodId, this.exportFormat});
  final String kind;
  final DateTime from;
  final DateTime to;
  final String? zoneId;
  final String? status;
  final String? cityId;
  final String? categoryId;
  final String? paymentMethodId;
  final String? exportFormat;
  factory ReportRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReportRequest", json);
    return ReportRequest(
    kind: json["kind"] as String,
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
    zoneId: json["zoneId"] == null ? null : json["zoneId"] as String,
    status: json["status"] == null ? null : json["status"] as String,
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
    categoryId: json["categoryId"] == null ? null : json["categoryId"] as String,
    paymentMethodId: json["paymentMethodId"] == null ? null : json["paymentMethodId"] as String,
    exportFormat: json["exportFormat"] == null ? null : json["exportFormat"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "kind": kind,
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
    if (zoneId != null) "zoneId": zoneId!,
    if (status != null) "status": status!,
    if (cityId != null) "cityId": cityId!,
    if (categoryId != null) "categoryId": categoryId!,
    if (paymentMethodId != null) "paymentMethodId": paymentMethodId!,
    if (exportFormat != null) "exportFormat": exportFormat!,
  };
    WireValidator.requireValid("ReportRequest", json);
    return json;
  }
}

final class ReportRow {
  const ReportRow({required this.id, required this.label, required this.metrics});
  final String id;
  final String label;
  final List<Metric> metrics;
  factory ReportRow.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReportRow", json);
    return ReportRow(
    id: json["id"] as String,
    label: json["label"] as String,
    metrics: (json["metrics"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "label": label,
    "metrics": metrics.map((e) => e.toJson()).toList(growable: false),
  };
    WireValidator.requireValid("ReportRow", json);
    return json;
  }
}

final class ExportJob {
  const ExportJob({required this.id, required this.status, this.downloadUrl, this.expiresAt});
  final String id;
  final String status;
  final String? downloadUrl;
  final DateTime? expiresAt;
  factory ExportJob.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ExportJob", json);
    return ExportJob(
    id: json["id"] as String,
    status: json["status"] as String,
    downloadUrl: json["downloadUrl"] == null ? null : json["downloadUrl"] as String,
    expiresAt: json["expiresAt"] == null ? null : DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "status": status,
    if (downloadUrl != null) "downloadUrl": downloadUrl!,
    if (expiresAt != null) "expiresAt": expiresAt!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ExportJob", json);
    return json;
  }
}

final class Setting {
  const Setting({required this.key, required this.value, required this.version});
  final String key;
  final String value;
  final int version;
  factory Setting.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Setting", json);
    return Setting(
    key: json["key"] as String,
    value: json["value"] as String,
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "key": key,
    "value": value,
    "version": version,
  };
    WireValidator.requireValid("Setting", json);
    return json;
  }
}

final class SettingInput {
  const SettingInput({required this.value});
  final String value;
  factory SettingInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SettingInput", json);
    return SettingInput(
    value: json["value"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "value": value,
  };
    WireValidator.requireValid("SettingInput", json);
    return json;
  }
}

final class AuditEvent {
  const AuditEvent({required this.id, required this.actorId, required this.action, required this.resourceType, this.resourceId, required this.occurredAt, required this.correlationId, required this.actorDisplayName});
  final String id;
  final String actorId;
  final String action;
  final String resourceType;
  final String? resourceId;
  final DateTime occurredAt;
  final String correlationId;
  final String actorDisplayName;
  factory AuditEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AuditEvent", json);
    return AuditEvent(
    id: json["id"] as String,
    actorId: json["actorId"] as String,
    action: json["action"] as String,
    resourceType: json["resourceType"] as String,
    resourceId: json["resourceId"] == null ? null : json["resourceId"] as String,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
    correlationId: json["correlationId"] as String,
    actorDisplayName: json["actorDisplayName"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "actorId": actorId,
    "action": action,
    "resourceType": resourceType,
    if (resourceId != null) "resourceId": resourceId!,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
    "correlationId": correlationId,
    "actorDisplayName": actorDisplayName,
  };
    WireValidator.requireValid("AuditEvent", json);
    return json;
  }
}

final class SystemStatus {
  const SystemStatus({required this.status, required this.checkedAt, required this.services, required this.pendingJobs, this.lastIncidentSummary});
  final String status;
  final DateTime checkedAt;
  final List<ServiceStatus> services;
  final int pendingJobs;
  final String? lastIncidentSummary;
  factory SystemStatus.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SystemStatus", json);
    return SystemStatus(
    status: json["status"] as String,
    checkedAt: DateTime.parse(json["checkedAt"] as String),
    services: (json["services"] as List<dynamic>).map((e) => ServiceStatus.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    pendingJobs: json["pendingJobs"] as int,
    lastIncidentSummary: json["lastIncidentSummary"] == null ? null : json["lastIncidentSummary"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "status": status,
    "checkedAt": checkedAt.toUtc().toIso8601String(),
    "services": services.map((e) => e.toJson()).toList(growable: false),
    "pendingJobs": pendingJobs,
    if (lastIncidentSummary != null) "lastIncidentSummary": lastIncidentSummary!,
  };
    WireValidator.requireValid("SystemStatus", json);
    return json;
  }
}

final class ZoneDemand {
  const ZoneDemand({required this.zoneId, required this.zoneName, required this.demand, required this.availableCaptains, required this.pendingTrips});
  final String zoneId;
  final String zoneName;
  final String demand;
  final int availableCaptains;
  final int pendingTrips;
  factory ZoneDemand.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZoneDemand", json);
    return ZoneDemand(
    zoneId: json["zoneId"] as String,
    zoneName: json["zoneName"] as String,
    demand: json["demand"] as String,
    availableCaptains: json["availableCaptains"] as int,
    pendingTrips: json["pendingTrips"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "zoneId": zoneId,
    "zoneName": zoneName,
    "demand": demand,
    "availableCaptains": availableCaptains,
    "pendingTrips": pendingTrips,
  };
    WireValidator.requireValid("ZoneDemand", json);
    return json;
  }
}

final class FleetSnapshot {
  const FleetSnapshot({required this.available, required this.busy, required this.offline, required this.zones, required this.observedAt});
  final int available;
  final int busy;
  final int offline;
  final List<ZoneDemand> zones;
  final DateTime observedAt;
  factory FleetSnapshot.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FleetSnapshot", json);
    return FleetSnapshot(
    available: json["available"] as int,
    busy: json["busy"] as int,
    offline: json["offline"] as int,
    zones: (json["zones"] as List<dynamic>).map((e) => ZoneDemand.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    observedAt: DateTime.parse(json["observedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "available": available,
    "busy": busy,
    "offline": offline,
    "zones": zones.map((e) => e.toJson()).toList(growable: false),
    "observedAt": observedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("FleetSnapshot", json);
    return json;
  }
}

final class FraudReview {
  const FraudReview({required this.id, required this.reference, required this.alertType, required this.paymentId, required this.amount, required this.accountReference, required this.evidenceSummary, required this.status, required this.version});
  final String id;
  final String reference;
  final String alertType;
  final String paymentId;
  final Money amount;
  final String accountReference;
  final String evidenceSummary;
  final String status;
  final int version;
  factory FraudReview.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FraudReview", json);
    return FraudReview(
    id: json["id"] as String,
    reference: json["reference"] as String,
    alertType: json["alertType"] as String,
    paymentId: json["paymentId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    accountReference: json["accountReference"] as String,
    evidenceSummary: json["evidenceSummary"] as String,
    status: json["status"] as String,
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "reference": reference,
    "alertType": alertType,
    "paymentId": paymentId,
    "amount": amount.toJson(),
    "accountReference": accountReference,
    "evidenceSummary": evidenceSummary,
    "status": status,
    "version": version,
  };
    WireValidator.requireValid("FraudReview", json);
    return json;
  }
}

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

final class PaymentProviderStatus {
  const PaymentProviderStatus({required this.id, required this.name, required this.status, required this.mode, this.lastReconciledAt, required this.successBasisPoints, required this.version, required this.enabled});
  final String id;
  final String name;
  final String status;
  final String mode;
  final DateTime? lastReconciledAt;
  final int successBasisPoints;
  final int version;
  final bool enabled;
  factory PaymentProviderStatus.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentProviderStatus", json);
    return PaymentProviderStatus(
    id: json["id"] as String,
    name: json["name"] as String,
    status: json["status"] as String,
    mode: json["mode"] as String,
    lastReconciledAt: json["lastReconciledAt"] == null ? null : DateTime.parse(json["lastReconciledAt"] as String),
    successBasisPoints: json["successBasisPoints"] as int,
    version: json["version"] as int,
    enabled: json["enabled"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "name": name,
    "status": status,
    "mode": mode,
    if (lastReconciledAt != null) "lastReconciledAt": lastReconciledAt!.toUtc().toIso8601String(),
    "successBasisPoints": successBasisPoints,
    "version": version,
    "enabled": enabled,
  };
    WireValidator.requireValid("PaymentProviderStatus", json);
    return json;
  }
}

final class ContactSession {
  const ContactSession({required this.contactUri, required this.expiresAt});
  final String contactUri;
  final DateTime expiresAt;
  factory ContactSession.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ContactSession", json);
    return ContactSession(
    contactUri: json["contactUri"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "contactUri": contactUri,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ContactSession", json);
    return json;
  }
}

final class LiveEvent {
  const LiveEvent({required this.eventId, required this.sequence, required this.occurredAt, required this.typeValue, required this.resourceId, required this.version});
  final String eventId;
  final int sequence;
  final DateTime occurredAt;
  final String typeValue;
  final String resourceId;
  final int version;
  factory LiveEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("LiveEvent", json);
    return LiveEvent(
    eventId: json["eventId"] as String,
    sequence: json["sequence"] as int,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
    typeValue: json["type"] as String,
    resourceId: json["resourceId"] as String,
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "eventId": eventId,
    "sequence": sequence,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
    "type": typeValue,
    "resourceId": resourceId,
    "version": version,
  };
    WireValidator.requireValid("LiveEvent", json);
    return json;
  }
}

final class TripStartCode {
  const TripStartCode({required this.code, required this.expiresAt});
  final String code;
  final DateTime expiresAt;
  factory TripStartCode.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripStartCode", json);
    return TripStartCode(
    code: json["code"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "code": code,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("TripStartCode", json);
    return json;
  }
}

final class FareOptions {
  const FareOptions({required this.quotes, this.route});
  final List<FareQuote> quotes;
  final RouteGeometry? route;
  factory FareOptions.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FareOptions", json);
    return FareOptions(
    quotes: (json["quotes"] as List<dynamic>).map((e) => FareQuote.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    route: json["route"] == null ? null : RouteGeometry.fromJson(json["route"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "quotes": quotes.map((e) => e.toJson()).toList(growable: false),
    if (route != null) "route": route!.toJson(),
  };
    WireValidator.requireValid("FareOptions", json);
    return json;
  }
}

final class CaptainLocation {
  const CaptainLocation({required this.captainId, required this.location, required this.availability});
  final String captainId;
  final LocationUpdate location;
  final String availability;
  factory CaptainLocation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainLocation", json);
    return CaptainLocation(
    captainId: json["captainId"] as String,
    location: LocationUpdate.fromJson(json["location"] as Map<String, dynamic>),
    availability: json["availability"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "captainId": captainId,
    "location": location.toJson(),
    "availability": availability,
  };
    WireValidator.requireValid("CaptainLocation", json);
    return json;
  }
}

final class StreamEventHeader {
  const StreamEventHeader({required this.eventId, required this.streamId, required this.sequence, required this.occurredAt, required this.resourceVersion});
  final String eventId;
  final String streamId;
  final int sequence;
  final DateTime occurredAt;
  final int resourceVersion;
  factory StreamEventHeader.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StreamEventHeader", json);
    return StreamEventHeader(
    eventId: json["eventId"] as String,
    streamId: json["streamId"] as String,
    sequence: json["sequence"] as int,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
    resourceVersion: json["resourceVersion"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "eventId": eventId,
    "streamId": streamId,
    "sequence": sequence,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
    "resourceVersion": resourceVersion,
  };
    WireValidator.requireValid("StreamEventHeader", json);
    return json;
  }
}

final class TripChangedEvent {
  const TripChangedEvent({required this.header, required this.tripId, required this.status});
  final StreamEventHeader header;
  final String tripId;
  final String status;
  factory TripChangedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripChangedEvent", json);
    return TripChangedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    tripId: json["tripId"] as String,
    status: json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "tripId": tripId,
    "status": status,
  };
    WireValidator.requireValid("TripChangedEvent", json);
    return json;
  }
}

final class OfferChangedEvent {
  const OfferChangedEvent({required this.header, required this.offerId, required this.status, required this.expiresAt});
  final StreamEventHeader header;
  final String offerId;
  final String status;
  final DateTime expiresAt;
  factory OfferChangedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("OfferChangedEvent", json);
    return OfferChangedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    offerId: json["offerId"] as String,
    status: json["status"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "offerId": offerId,
    "status": status,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("OfferChangedEvent", json);
    return json;
  }
}

final class TripLocationEvent {
  const TripLocationEvent({required this.header, required this.tripId, required this.location});
  final StreamEventHeader header;
  final String tripId;
  final LocationUpdate location;
  factory TripLocationEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripLocationEvent", json);
    return TripLocationEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    tripId: json["tripId"] as String,
    location: LocationUpdate.fromJson(json["location"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "tripId": tripId,
    "location": location.toJson(),
  };
    WireValidator.requireValid("TripLocationEvent", json);
    return json;
  }
}

final class PaymentChangedEvent {
  const PaymentChangedEvent({required this.header, required this.paymentId, required this.status});
  final StreamEventHeader header;
  final String paymentId;
  final String status;
  factory PaymentChangedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentChangedEvent", json);
    return PaymentChangedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    paymentId: json["paymentId"] as String,
    status: json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "paymentId": paymentId,
    "status": status,
  };
    WireValidator.requireValid("PaymentChangedEvent", json);
    return json;
  }
}

final class WalletChangedEvent {
  const WalletChangedEvent({required this.header, required this.walletId});
  final StreamEventHeader header;
  final String walletId;
  factory WalletChangedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("WalletChangedEvent", json);
    return WalletChangedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    walletId: json["walletId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "walletId": walletId,
  };
    WireValidator.requireValid("WalletChangedEvent", json);
    return json;
  }
}

final class NoticeCreatedEvent {
  const NoticeCreatedEvent({required this.header, required this.noticeId});
  final StreamEventHeader header;
  final String noticeId;
  factory NoticeCreatedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("NoticeCreatedEvent", json);
    return NoticeCreatedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    noticeId: json["noticeId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "noticeId": noticeId,
  };
    WireValidator.requireValid("NoticeCreatedEvent", json);
    return json;
  }
}

final class CaptainAvailabilityEvent {
  const CaptainAvailabilityEvent({required this.header, required this.captainId, required this.availability});
  final StreamEventHeader header;
  final String captainId;
  final String availability;
  factory CaptainAvailabilityEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainAvailabilityEvent", json);
    return CaptainAvailabilityEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    captainId: json["captainId"] as String,
    availability: json["availability"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "captainId": captainId,
    "availability": availability,
  };
    WireValidator.requireValid("CaptainAvailabilityEvent", json);
    return json;
  }
}

final class Health {
  const Health({required this.status});
  final String status;
  factory Health.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Health", json);
    return Health(
    status: json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "status": status,
  };
    WireValidator.requireValid("Health", json);
    return json;
  }
}

final class StaffPage {
  const StaffPage({required this.items, this.nextCursor});
  final List<Staff> items;
  final String? nextCursor;
  factory StaffPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffPage", json);
    return StaffPage(
    items: (json["items"] as List<dynamic>).map((e) => Staff.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("StaffPage", json);
    return json;
  }
}

final class ApprovalPage {
  const ApprovalPage({required this.items, this.nextCursor});
  final List<Approval> items;
  final String? nextCursor;
  factory ApprovalPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ApprovalPage", json);
    return ApprovalPage(
    items: (json["items"] as List<dynamic>).map((e) => Approval.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ApprovalPage", json);
    return json;
  }
}

final class ProfilePage {
  const ProfilePage({required this.items, this.nextCursor});
  final List<Profile> items;
  final String? nextCursor;
  factory ProfilePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ProfilePage", json);
    return ProfilePage(
    items: (json["items"] as List<dynamic>).map((e) => Profile.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ProfilePage", json);
    return json;
  }
}

final class SavedPlacePage {
  const SavedPlacePage({required this.items, this.nextCursor});
  final List<SavedPlace> items;
  final String? nextCursor;
  factory SavedPlacePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SavedPlacePage", json);
    return SavedPlacePage(
    items: (json["items"] as List<dynamic>).map((e) => SavedPlace.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("SavedPlacePage", json);
    return json;
  }
}

final class AddressPage {
  const AddressPage({required this.items, this.nextCursor});
  final List<Address> items;
  final String? nextCursor;
  factory AddressPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AddressPage", json);
    return AddressPage(
    items: (json["items"] as List<dynamic>).map((e) => Address.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("AddressPage", json);
    return json;
  }
}

final class DocumentPage {
  const DocumentPage({required this.items, this.nextCursor});
  final List<Document> items;
  final String? nextCursor;
  factory DocumentPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DocumentPage", json);
    return DocumentPage(
    items: (json["items"] as List<dynamic>).map((e) => Document.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("DocumentPage", json);
    return json;
  }
}

final class CaptainPage {
  const CaptainPage({required this.items, this.nextCursor});
  final List<Captain> items;
  final String? nextCursor;
  factory CaptainPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainPage", json);
    return CaptainPage(
    items: (json["items"] as List<dynamic>).map((e) => Captain.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("CaptainPage", json);
    return json;
  }
}

final class VehiclePage {
  const VehiclePage({required this.items, this.nextCursor});
  final List<Vehicle> items;
  final String? nextCursor;
  factory VehiclePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehiclePage", json);
    return VehiclePage(
    items: (json["items"] as List<dynamic>).map((e) => Vehicle.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("VehiclePage", json);
    return json;
  }
}

final class VehicleCategoryPage {
  const VehicleCategoryPage({required this.items, this.nextCursor});
  final List<VehicleCategory> items;
  final String? nextCursor;
  factory VehicleCategoryPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleCategoryPage", json);
    return VehicleCategoryPage(
    items: (json["items"] as List<dynamic>).map((e) => VehicleCategory.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("VehicleCategoryPage", json);
    return json;
  }
}

final class ZonePage {
  const ZonePage({required this.items, this.nextCursor});
  final List<Zone> items;
  final String? nextCursor;
  factory ZonePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZonePage", json);
    return ZonePage(
    items: (json["items"] as List<dynamic>).map((e) => Zone.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ZonePage", json);
    return json;
  }
}

final class PricingRulePage {
  const PricingRulePage({required this.items, this.nextCursor});
  final List<PricingRule> items;
  final String? nextCursor;
  factory PricingRulePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PricingRulePage", json);
    return PricingRulePage(
    items: (json["items"] as List<dynamic>).map((e) => PricingRule.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PricingRulePage", json);
    return json;
  }
}

final class TripOfferPage {
  const TripOfferPage({required this.items, this.nextCursor});
  final List<TripOffer> items;
  final String? nextCursor;
  factory TripOfferPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripOfferPage", json);
    return TripOfferPage(
    items: (json["items"] as List<dynamic>).map((e) => TripOffer.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("TripOfferPage", json);
    return json;
  }
}

final class DispatchRulePage {
  const DispatchRulePage({required this.items, this.nextCursor});
  final List<DispatchRule> items;
  final String? nextCursor;
  factory DispatchRulePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DispatchRulePage", json);
    return DispatchRulePage(
    items: (json["items"] as List<dynamic>).map((e) => DispatchRule.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("DispatchRulePage", json);
    return json;
  }
}

final class TripPage {
  const TripPage({required this.items, this.nextCursor});
  final List<Trip> items;
  final String? nextCursor;
  factory TripPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripPage", json);
    return TripPage(
    items: (json["items"] as List<dynamic>).map((e) => Trip.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("TripPage", json);
    return json;
  }
}

final class IncidentPage {
  const IncidentPage({required this.items, this.nextCursor});
  final List<Incident> items;
  final String? nextCursor;
  factory IncidentPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("IncidentPage", json);
    return IncidentPage(
    items: (json["items"] as List<dynamic>).map((e) => Incident.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("IncidentPage", json);
    return json;
  }
}

final class LedgerEntryPage {
  const LedgerEntryPage({required this.items, this.nextCursor});
  final List<LedgerEntry> items;
  final String? nextCursor;
  factory LedgerEntryPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("LedgerEntryPage", json);
    return LedgerEntryPage(
    items: (json["items"] as List<dynamic>).map((e) => LedgerEntry.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("LedgerEntryPage", json);
    return json;
  }
}

final class PaymentMethodPage {
  const PaymentMethodPage({required this.items, this.nextCursor});
  final List<PaymentMethod> items;
  final String? nextCursor;
  factory PaymentMethodPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentMethodPage", json);
    return PaymentMethodPage(
    items: (json["items"] as List<dynamic>).map((e) => PaymentMethod.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PaymentMethodPage", json);
    return json;
  }
}

final class PaymentIntentPage {
  const PaymentIntentPage({required this.items, this.nextCursor});
  final List<PaymentIntent> items;
  final String? nextCursor;
  factory PaymentIntentPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentIntentPage", json);
    return PaymentIntentPage(
    items: (json["items"] as List<dynamic>).map((e) => PaymentIntent.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PaymentIntentPage", json);
    return json;
  }
}

final class RefundPage {
  const RefundPage({required this.items, this.nextCursor});
  final List<Refund> items;
  final String? nextCursor;
  factory RefundPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RefundPage", json);
    return RefundPage(
    items: (json["items"] as List<dynamic>).map((e) => Refund.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("RefundPage", json);
    return json;
  }
}

final class WithdrawalPage {
  const WithdrawalPage({required this.items, this.nextCursor});
  final List<Withdrawal> items;
  final String? nextCursor;
  factory WithdrawalPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("WithdrawalPage", json);
    return WithdrawalPage(
    items: (json["items"] as List<dynamic>).map((e) => Withdrawal.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("WithdrawalPage", json);
    return json;
  }
}

final class SettlementPage {
  const SettlementPage({required this.items, this.nextCursor});
  final List<Settlement> items;
  final String? nextCursor;
  factory SettlementPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SettlementPage", json);
    return SettlementPage(
    items: (json["items"] as List<dynamic>).map((e) => Settlement.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("SettlementPage", json);
    return json;
  }
}

final class ExpensePage {
  const ExpensePage({required this.items, this.nextCursor});
  final List<Expense> items;
  final String? nextCursor;
  factory ExpensePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ExpensePage", json);
    return ExpensePage(
    items: (json["items"] as List<dynamic>).map((e) => Expense.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ExpensePage", json);
    return json;
  }
}

final class PromotionPage {
  const PromotionPage({required this.items, this.nextCursor});
  final List<Promotion> items;
  final String? nextCursor;
  factory PromotionPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PromotionPage", json);
    return PromotionPage(
    items: (json["items"] as List<dynamic>).map((e) => Promotion.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PromotionPage", json);
    return json;
  }
}

final class IncentivePage {
  const IncentivePage({required this.items, this.nextCursor});
  final List<Incentive> items;
  final String? nextCursor;
  factory IncentivePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("IncentivePage", json);
    return IncentivePage(
    items: (json["items"] as List<dynamic>).map((e) => Incentive.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("IncentivePage", json);
    return json;
  }
}

final class NoticePage {
  const NoticePage({required this.items, this.nextCursor});
  final List<Notice> items;
  final String? nextCursor;
  factory NoticePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("NoticePage", json);
    return NoticePage(
    items: (json["items"] as List<dynamic>).map((e) => Notice.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("NoticePage", json);
    return json;
  }
}

final class TicketPage {
  const TicketPage({required this.items, this.nextCursor});
  final List<Ticket> items;
  final String? nextCursor;
  factory TicketPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TicketPage", json);
    return TicketPage(
    items: (json["items"] as List<dynamic>).map((e) => Ticket.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("TicketPage", json);
    return json;
  }
}

final class ReportRowPage {
  const ReportRowPage({required this.items, this.nextCursor});
  final List<ReportRow> items;
  final String? nextCursor;
  factory ReportRowPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReportRowPage", json);
    return ReportRowPage(
    items: (json["items"] as List<dynamic>).map((e) => ReportRow.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ReportRowPage", json);
    return json;
  }
}

final class LiveEventPage {
  const LiveEventPage({required this.items, this.nextCursor});
  final List<LiveEvent> items;
  final String? nextCursor;
  factory LiveEventPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("LiveEventPage", json);
    return LiveEventPage(
    items: (json["items"] as List<dynamic>).map((e) => LiveEvent.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("LiveEventPage", json);
    return json;
  }
}

final class SettingPage {
  const SettingPage({required this.items, this.nextCursor});
  final List<Setting> items;
  final String? nextCursor;
  factory SettingPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SettingPage", json);
    return SettingPage(
    items: (json["items"] as List<dynamic>).map((e) => Setting.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("SettingPage", json);
    return json;
  }
}

final class AuditEventPage {
  const AuditEventPage({required this.items, this.nextCursor});
  final List<AuditEvent> items;
  final String? nextCursor;
  factory AuditEventPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AuditEventPage", json);
    return AuditEventPage(
    items: (json["items"] as List<dynamic>).map((e) => AuditEvent.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("AuditEventPage", json);
    return json;
  }
}

final class CaptainLocationPage {
  const CaptainLocationPage({required this.items, this.nextCursor});
  final List<CaptainLocation> items;
  final String? nextCursor;
  factory CaptainLocationPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainLocationPage", json);
    return CaptainLocationPage(
    items: (json["items"] as List<dynamic>).map((e) => CaptainLocation.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("CaptainLocationPage", json);
    return json;
  }
}

final class ReceivedRatingPage {
  const ReceivedRatingPage({required this.items, this.nextCursor});
  final List<ReceivedRating> items;
  final String? nextCursor;
  factory ReceivedRatingPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReceivedRatingPage", json);
    return ReceivedRatingPage(
    items: (json["items"] as List<dynamic>).map((e) => ReceivedRating.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ReceivedRatingPage", json);
    return json;
  }
}

final class ReconciliationPage {
  const ReconciliationPage({required this.items, this.nextCursor});
  final List<Reconciliation> items;
  final String? nextCursor;
  factory ReconciliationPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReconciliationPage", json);
    return ReconciliationPage(
    items: (json["items"] as List<dynamic>).map((e) => Reconciliation.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("ReconciliationPage", json);
    return json;
  }
}

final class PaymentProviderStatusPage {
  const PaymentProviderStatusPage({required this.items, this.nextCursor});
  final List<PaymentProviderStatus> items;
  final String? nextCursor;
  factory PaymentProviderStatusPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentProviderStatusPage", json);
    return PaymentProviderStatusPage(
    items: (json["items"] as List<dynamic>).map((e) => PaymentProviderStatus.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PaymentProviderStatusPage", json);
    return json;
  }
}

final class City {
  const City({required this.id, required this.name, required this.enabled});
  final String id;
  final String name;
  final bool enabled;
  factory City.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("City", json);
    return City(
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
    WireValidator.requireValid("City", json);
    return json;
  }
}

final class PhoneChangeRequest {
  const PhoneChangeRequest({required this.newPhone});
  final String newPhone;
  factory PhoneChangeRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PhoneChangeRequest", json);
    return PhoneChangeRequest(
    newPhone: json["newPhone"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "newPhone": newPhone,
  };
    WireValidator.requireValid("PhoneChangeRequest", json);
    return json;
  }
}

final class PhoneChangeConfirmation {
  const PhoneChangeConfirmation({required this.challengeId, required this.code});
  final String challengeId;
  final String code;
  factory PhoneChangeConfirmation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PhoneChangeConfirmation", json);
    return PhoneChangeConfirmation(
    challengeId: json["challengeId"] as String,
    code: json["code"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "challengeId": challengeId,
    "code": code,
  };
    WireValidator.requireValid("PhoneChangeConfirmation", json);
    return json;
  }
}

final class CaptainRegistration {
  const CaptainRegistration({required this.fullName, required this.cityId});
  final String fullName;
  final String cityId;
  factory CaptainRegistration.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainRegistration", json);
    return CaptainRegistration(
    fullName: json["fullName"] as String,
    cityId: json["cityId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "fullName": fullName,
    "cityId": cityId,
  };
    WireValidator.requireValid("CaptainRegistration", json);
    return json;
  }
}

final class CaptainIdentitySubmission {
  const CaptainIdentitySubmission({required this.nationalNumber, required this.identityUploadId, required this.drivingLicenseUploadId});
  final String nationalNumber;
  final String identityUploadId;
  final String drivingLicenseUploadId;
  factory CaptainIdentitySubmission.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainIdentitySubmission", json);
    return CaptainIdentitySubmission(
    nationalNumber: json["nationalNumber"] as String,
    identityUploadId: json["identityUploadId"] as String,
    drivingLicenseUploadId: json["drivingLicenseUploadId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "nationalNumber": nationalNumber,
    "identityUploadId": identityUploadId,
    "drivingLicenseUploadId": drivingLicenseUploadId,
  };
    WireValidator.requireValid("CaptainIdentitySubmission", json);
    return json;
  }
}

final class FileUploadRequest {
  const FileUploadRequest({required this.fileName, required this.contentType, required this.sizeBytes, required this.sha256, required this.purpose});
  final String fileName;
  final String contentType;
  final int sizeBytes;
  final String sha256;
  final String purpose;
  factory FileUploadRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FileUploadRequest", json);
    return FileUploadRequest(
    fileName: json["fileName"] as String,
    contentType: json["contentType"] as String,
    sizeBytes: json["sizeBytes"] as int,
    sha256: json["sha256"] as String,
    purpose: json["purpose"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "fileName": fileName,
    "contentType": contentType,
    "sizeBytes": sizeBytes,
    "sha256": sha256,
    "purpose": purpose,
  };
    WireValidator.requireValid("FileUploadRequest", json);
    return json;
  }
}

final class Attachment {
  const Attachment({required this.id, required this.fileName, required this.contentType, required this.sizeBytes});
  final String id;
  final String fileName;
  final String contentType;
  final int sizeBytes;
  factory Attachment.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Attachment", json);
    return Attachment(
    id: json["id"] as String,
    fileName: json["fileName"] as String,
    contentType: json["contentType"] as String,
    sizeBytes: json["sizeBytes"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "fileName": fileName,
    "contentType": contentType,
    "sizeBytes": sizeBytes,
  };
    WireValidator.requireValid("Attachment", json);
    return json;
  }
}

final class AttachmentAccess {
  const AttachmentAccess({required this.url, required this.expiresAt});
  final String url;
  final DateTime expiresAt;
  factory AttachmentAccess.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AttachmentAccess", json);
    return AttachmentAccess(
    url: json["url"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "url": url,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("AttachmentAccess", json);
    return json;
  }
}

final class DocumentDecision {
  const DocumentDecision({required this.decision, this.reasonCode, this.reuploadInstructions});
  final String decision;
  final String? reasonCode;
  final String? reuploadInstructions;
  factory DocumentDecision.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DocumentDecision", json);
    return DocumentDecision(
    decision: json["decision"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    reuploadInstructions: json["reuploadInstructions"] == null ? null : json["reuploadInstructions"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "decision": decision,
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (reuploadInstructions != null) "reuploadInstructions": reuploadInstructions!,
  };
    WireValidator.requireValid("DocumentDecision", json);
    return json;
  }
}

final class AccountAction {
  const AccountAction({required this.action, required this.reasonCode, this.until, this.notes});
  final String action;
  final String reasonCode;
  final DateTime? until;
  final String? notes;
  factory AccountAction.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AccountAction", json);
    return AccountAction(
    action: json["action"] as String,
    reasonCode: json["reasonCode"] as String,
    until: json["until"] == null ? null : DateTime.parse(json["until"] as String),
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "action": action,
    "reasonCode": reasonCode,
    if (until != null) "until": until!.toUtc().toIso8601String(),
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("AccountAction", json);
    return json;
  }
}

final class AccountDeletionRequest {
  const AccountDeletionRequest({this.reasonCode, this.notes, required this.challengeId, required this.code});
  final String? reasonCode;
  final String? notes;
  final String challengeId;
  final String code;
  factory AccountDeletionRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AccountDeletionRequest", json);
    return AccountDeletionRequest(
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
    challengeId: json["challengeId"] as String,
    code: json["code"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (notes != null) "notes": notes!,
    "challengeId": challengeId,
    "code": code,
  };
    WireValidator.requireValid("AccountDeletionRequest", json);
    return json;
  }
}

final class RiderAdminSummary {
  const RiderAdminSummary({required this.profile, required this.wallet, required this.tripCount, required this.cancelledTripCount, required this.openTicketCount, this.rating, required this.referenceNumber});
  final Profile profile;
  final Wallet wallet;
  final int tripCount;
  final int cancelledTripCount;
  final int openTicketCount;
  final double? rating;
  final String referenceNumber;
  factory RiderAdminSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RiderAdminSummary", json);
    return RiderAdminSummary(
    profile: Profile.fromJson(json["profile"] as Map<String, dynamic>),
    wallet: Wallet.fromJson(json["wallet"] as Map<String, dynamic>),
    tripCount: json["tripCount"] as int,
    cancelledTripCount: json["cancelledTripCount"] as int,
    openTicketCount: json["openTicketCount"] as int,
    rating: json["rating"] == null ? null : (json["rating"] as num).toDouble(),
    referenceNumber: json["referenceNumber"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "profile": profile.toJson(),
    "wallet": wallet.toJson(),
    "tripCount": tripCount,
    "cancelledTripCount": cancelledTripCount,
    "openTicketCount": openTicketCount,
    if (rating != null) "rating": rating!,
    "referenceNumber": referenceNumber,
  };
    WireValidator.requireValid("RiderAdminSummary", json);
    return json;
  }
}

final class CityPage {
  const CityPage({required this.items, this.nextCursor});
  final List<City> items;
  final String? nextCursor;
  factory CityPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CityPage", json);
    return CityPage(
    items: (json["items"] as List<dynamic>).map((e) => City.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("CityPage", json);
    return json;
  }
}

final class CancellationQuote {
  const CancellationQuote({required this.tripId, required this.reasonCode, required this.fee, required this.currency, required this.canCancel, this.reason, required this.expiresAt, required this.tripVersion, required this.id});
  final String tripId;
  final String reasonCode;
  final Money fee;
  final String currency;
  final bool canCancel;
  final String? reason;
  final DateTime expiresAt;
  final int tripVersion;
  final String id;
  factory CancellationQuote.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CancellationQuote", json);
    return CancellationQuote(
    tripId: json["tripId"] as String,
    reasonCode: json["reasonCode"] as String,
    fee: Money.fromJson(json["fee"] as Map<String, dynamic>),
    currency: json["currency"] as String,
    canCancel: json["canCancel"] as bool,
    reason: json["reason"] == null ? null : json["reason"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
    tripVersion: json["tripVersion"] as int,
    id: json["id"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "reasonCode": reasonCode,
    "fee": fee.toJson(),
    "currency": currency,
    "canCancel": canCancel,
    if (reason != null) "reason": reason!,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
    "tripVersion": tripVersion,
    "id": id,
  };
    WireValidator.requireValid("CancellationQuote", json);
    return json;
  }
}

final class CancellationRequest {
  const CancellationRequest({required this.reasonCode});
  final String reasonCode;
  factory CancellationRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CancellationRequest", json);
    return CancellationRequest(
    reasonCode: json["reasonCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "reasonCode": reasonCode,
  };
    WireValidator.requireValid("CancellationRequest", json);
    return json;
  }
}

final class TripCashConfirmation {
  const TripCashConfirmation({required this.tripId, required this.amount, required this.confirmedAt});
  final String tripId;
  final Money amount;
  final DateTime confirmedAt;
  factory TripCashConfirmation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripCashConfirmation", json);
    return TripCashConfirmation(
    tripId: json["tripId"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    confirmedAt: DateTime.parse(json["confirmedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "amount": amount.toJson(),
    "confirmedAt": confirmedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("TripCashConfirmation", json);
    return json;
  }
}

final class TripFinancialSummary {
  const TripFinancialSummary({required this.tripId, required this.fare, required this.commission, required this.netEarnings, required this.cashCollected, required this.distanceMeters, required this.durationSeconds});
  final String tripId;
  final Money fare;
  final Money commission;
  final Money netEarnings;
  final Money cashCollected;
  final int distanceMeters;
  final int durationSeconds;
  factory TripFinancialSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripFinancialSummary", json);
    return TripFinancialSummary(
    tripId: json["tripId"] as String,
    fare: Money.fromJson(json["fare"] as Map<String, dynamic>),
    commission: Money.fromJson(json["commission"] as Map<String, dynamic>),
    netEarnings: Money.fromJson(json["netEarnings"] as Map<String, dynamic>),
    cashCollected: Money.fromJson(json["cashCollected"] as Map<String, dynamic>),
    distanceMeters: json["distanceMeters"] as int,
    durationSeconds: json["durationSeconds"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "fare": fare.toJson(),
    "commission": commission.toJson(),
    "netEarnings": netEarnings.toJson(),
    "cashCollected": cashCollected.toJson(),
    "distanceMeters": distanceMeters,
    "durationSeconds": durationSeconds,
  };
    WireValidator.requireValid("TripFinancialSummary", json);
    return json;
  }
}

final class DispatchCandidate {
  const DispatchCandidate({required this.captainId, required this.displayName, required this.pickupEtaSeconds, required this.pickupDistanceMeters, this.rating, required this.available});
  final String captainId;
  final String displayName;
  final int pickupEtaSeconds;
  final int pickupDistanceMeters;
  final double? rating;
  final bool available;
  factory DispatchCandidate.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DispatchCandidate", json);
    return DispatchCandidate(
    captainId: json["captainId"] as String,
    displayName: json["displayName"] as String,
    pickupEtaSeconds: json["pickupEtaSeconds"] as int,
    pickupDistanceMeters: json["pickupDistanceMeters"] as int,
    rating: json["rating"] == null ? null : (json["rating"] as num).toDouble(),
    available: json["available"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "captainId": captainId,
    "displayName": displayName,
    "pickupEtaSeconds": pickupEtaSeconds,
    "pickupDistanceMeters": pickupDistanceMeters,
    if (rating != null) "rating": rating!,
    "available": available,
  };
    WireValidator.requireValid("DispatchCandidate", json);
    return json;
  }
}

final class TripReassignment {
  const TripReassignment({required this.captainId, required this.reasonCode, this.notes});
  final String captainId;
  final String reasonCode;
  final String? notes;
  factory TripReassignment.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripReassignment", json);
    return TripReassignment(
    captainId: json["captainId"] as String,
    reasonCode: json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "captainId": captainId,
    "reasonCode": reasonCode,
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("TripReassignment", json);
    return json;
  }
}

final class ZoneDemandMap {
  const ZoneDemandMap({required this.zones, required this.generatedAt});
  final List<ZoneDemand> zones;
  final DateTime generatedAt;
  factory ZoneDemandMap.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ZoneDemandMap", json);
    return ZoneDemandMap(
    zones: (json["zones"] as List<dynamic>).map((e) => ZoneDemand.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    generatedAt: DateTime.parse(json["generatedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "zones": zones.map((e) => e.toJson()).toList(growable: false),
    "generatedAt": generatedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ZoneDemandMap", json);
    return json;
  }
}

final class HomewardMode {
  const HomewardMode({required this.destination, required this.until, required this.enabled});
  final GeoPoint destination;
  final DateTime until;
  final bool enabled;
  factory HomewardMode.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("HomewardMode", json);
    return HomewardMode(
    destination: GeoPoint.fromJson(json["destination"] as Map<String, dynamic>),
    until: DateTime.parse(json["until"] as String),
    enabled: json["enabled"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "destination": destination.toJson(),
    "until": until.toUtc().toIso8601String(),
    "enabled": enabled,
  };
    WireValidator.requireValid("HomewardMode", json);
    return json;
  }
}

final class ShiftSummary {
  const ShiftSummary({required this.tripCount, required this.onlineMinutes, required this.earnings, required this.from, required this.to});
  final int tripCount;
  final int onlineMinutes;
  final Money earnings;
  final DateTime from;
  final DateTime to;
  factory ShiftSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ShiftSummary", json);
    return ShiftSummary(
    tripCount: json["tripCount"] as int,
    onlineMinutes: json["onlineMinutes"] as int,
    earnings: Money.fromJson(json["earnings"] as Map<String, dynamic>),
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripCount": tripCount,
    "onlineMinutes": onlineMinutes,
    "earnings": earnings.toJson(),
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ShiftSummary", json);
    return json;
  }
}

final class VehicleCategoryInput {
  const VehicleCategoryInput({required this.name, required this.seats, required this.enabled, this.vehicleRequirements});
  final String name;
  final int seats;
  final bool enabled;
  final String? vehicleRequirements;
  factory VehicleCategoryInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleCategoryInput", json);
    return VehicleCategoryInput(
    name: json["name"] as String,
    seats: json["seats"] as int,
    enabled: json["enabled"] as bool,
    vehicleRequirements: json["vehicleRequirements"] == null ? null : json["vehicleRequirements"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "name": name,
    "seats": seats,
    "enabled": enabled,
    if (vehicleRequirements != null) "vehicleRequirements": vehicleRequirements!,
  };
    WireValidator.requireValid("VehicleCategoryInput", json);
    return json;
  }
}

final class DispatchCandidatePage {
  const DispatchCandidatePage({required this.items, this.nextCursor});
  final List<DispatchCandidate> items;
  final String? nextCursor;
  factory DispatchCandidatePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DispatchCandidatePage", json);
    return DispatchCandidatePage(
    items: (json["items"] as List<dynamic>).map((e) => DispatchCandidate.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("DispatchCandidatePage", json);
    return json;
  }
}

final class TopUpQuote {
  const TopUpQuote({required this.id, required this.amount, required this.fee, required this.total, required this.expiresAt});
  final String id;
  final Money amount;
  final Money fee;
  final Money total;
  final DateTime expiresAt;
  factory TopUpQuote.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TopUpQuote", json);
    return TopUpQuote(
    id: json["id"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    fee: Money.fromJson(json["fee"] as Map<String, dynamic>),
    total: Money.fromJson(json["total"] as Map<String, dynamic>),
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "amount": amount.toJson(),
    "fee": fee.toJson(),
    "total": total.toJson(),
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("TopUpQuote", json);
    return json;
  }
}

final class TransferQuote {
  const TransferQuote({required this.id, required this.recipientDisplayName, required this.maskedRecipient, required this.amount, required this.fee, required this.total, required this.expiresAt});
  final String id;
  final String recipientDisplayName;
  final String maskedRecipient;
  final Money amount;
  final Money fee;
  final Money total;
  final DateTime expiresAt;
  factory TransferQuote.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TransferQuote", json);
    return TransferQuote(
    id: json["id"] as String,
    recipientDisplayName: json["recipientDisplayName"] as String,
    maskedRecipient: json["maskedRecipient"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    fee: Money.fromJson(json["fee"] as Map<String, dynamic>),
    total: Money.fromJson(json["total"] as Map<String, dynamic>),
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "recipientDisplayName": recipientDisplayName,
    "maskedRecipient": maskedRecipient,
    "amount": amount.toJson(),
    "fee": fee.toJson(),
    "total": total.toJson(),
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("TransferQuote", json);
    return json;
  }
}

final class TransferQuoteRequest {
  const TransferQuoteRequest({required this.recipientPhone, required this.amount, this.notes});
  final String recipientPhone;
  final Money amount;
  final String? notes;
  factory TransferQuoteRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TransferQuoteRequest", json);
    return TransferQuoteRequest(
    recipientPhone: json["recipientPhone"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "recipientPhone": recipientPhone,
    "amount": amount.toJson(),
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("TransferQuoteRequest", json);
    return json;
  }
}

final class PayoutMethod {
  const PayoutMethod({required this.id, required this.providerId, required this.label, required this.maskedAccount, required this.active});
  final String id;
  final String providerId;
  final String label;
  final String maskedAccount;
  final bool active;
  factory PayoutMethod.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PayoutMethod", json);
    return PayoutMethod(
    id: json["id"] as String,
    providerId: json["providerId"] as String,
    label: json["label"] as String,
    maskedAccount: json["maskedAccount"] as String,
    active: json["active"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "providerId": providerId,
    "label": label,
    "maskedAccount": maskedAccount,
    "active": active,
  };
    WireValidator.requireValid("PayoutMethod", json);
    return json;
  }
}

final class PayoutMethodInput {
  const PayoutMethodInput({required this.providerId, required this.accountPhone});
  final String providerId;
  final String accountPhone;
  factory PayoutMethodInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PayoutMethodInput", json);
    return PayoutMethodInput(
    providerId: json["providerId"] as String,
    accountPhone: json["accountPhone"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "providerId": providerId,
    "accountPhone": accountPhone,
  };
    WireValidator.requireValid("PayoutMethodInput", json);
    return json;
  }
}

final class PaymentReceipt {
  const PaymentReceipt({required this.paymentId, required this.reference, required this.amount, required this.fee, required this.total, this.providerName, required this.status, required this.occurredAt});
  final String paymentId;
  final String reference;
  final Money amount;
  final Money fee;
  final Money total;
  final String? providerName;
  final String status;
  final DateTime occurredAt;
  factory PaymentReceipt.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentReceipt", json);
    return PaymentReceipt(
    paymentId: json["paymentId"] as String,
    reference: json["reference"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    fee: Money.fromJson(json["fee"] as Map<String, dynamic>),
    total: Money.fromJson(json["total"] as Map<String, dynamic>),
    providerName: json["providerName"] == null ? null : json["providerName"] as String,
    status: json["status"] as String,
    occurredAt: DateTime.parse(json["occurredAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "paymentId": paymentId,
    "reference": reference,
    "amount": amount.toJson(),
    "fee": fee.toJson(),
    "total": total.toJson(),
    if (providerName != null) "providerName": providerName!,
    "status": status,
    "occurredAt": occurredAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("PaymentReceipt", json);
    return json;
  }
}

final class SettlementDecision {
  const SettlementDecision({required this.decision, this.reasonCode, this.payoutMethodId, this.externalReference});
  final String decision;
  final String? reasonCode;
  final String? payoutMethodId;
  final String? externalReference;
  factory SettlementDecision.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SettlementDecision", json);
    return SettlementDecision(
    decision: json["decision"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    payoutMethodId: json["payoutMethodId"] == null ? null : json["payoutMethodId"] as String,
    externalReference: json["externalReference"] == null ? null : json["externalReference"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "decision": decision,
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (payoutMethodId != null) "payoutMethodId": payoutMethodId!,
    if (externalReference != null) "externalReference": externalReference!,
  };
    WireValidator.requireValid("SettlementDecision", json);
    return json;
  }
}

final class ExpenseInput {
  const ExpenseInput({required this.amount, required this.category, required this.incurredAt, this.notes});
  final Money amount;
  final String category;
  final DateTime incurredAt;
  final String? notes;
  factory ExpenseInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ExpenseInput", json);
    return ExpenseInput(
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    category: json["category"] as String,
    incurredAt: DateTime.parse(json["incurredAt"] as String),
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "amount": amount.toJson(),
    "category": category,
    "incurredAt": incurredAt.toUtc().toIso8601String(),
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("ExpenseInput", json);
    return json;
  }
}

final class ExpenseSummary {
  const ExpenseSummary({required this.totalExpenses, required this.netAfterExpenses, required this.from, required this.to});
  final Money totalExpenses;
  final Money netAfterExpenses;
  final DateTime from;
  final DateTime to;
  factory ExpenseSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ExpenseSummary", json);
    return ExpenseSummary(
    totalExpenses: Money.fromJson(json["totalExpenses"] as Map<String, dynamic>),
    netAfterExpenses: Money.fromJson(json["netAfterExpenses"] as Map<String, dynamic>),
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "totalExpenses": totalExpenses.toJson(),
    "netAfterExpenses": netAfterExpenses.toJson(),
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ExpenseSummary", json);
    return json;
  }
}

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

final class TopUpQuoteRequest {
  const TopUpQuoteRequest({required this.amount, required this.paymentMethodId});
  final Money amount;
  final String paymentMethodId;
  factory TopUpQuoteRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TopUpQuoteRequest", json);
    return TopUpQuoteRequest(
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    paymentMethodId: json["paymentMethodId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "amount": amount.toJson(),
    "paymentMethodId": paymentMethodId,
  };
    WireValidator.requireValid("TopUpQuoteRequest", json);
    return json;
  }
}

final class RiderPaymentProviderPage {
  const RiderPaymentProviderPage({required this.items, this.nextCursor});
  final List<RiderPaymentProvider> items;
  final String? nextCursor;
  factory RiderPaymentProviderPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RiderPaymentProviderPage", json);
    return RiderPaymentProviderPage(
    items: (json["items"] as List<dynamic>).map((e) => RiderPaymentProvider.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("RiderPaymentProviderPage", json);
    return json;
  }
}

final class PayoutMethodPage {
  const PayoutMethodPage({required this.items, this.nextCursor});
  final List<PayoutMethod> items;
  final String? nextCursor;
  factory PayoutMethodPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PayoutMethodPage", json);
    return PayoutMethodPage(
    items: (json["items"] as List<dynamic>).map((e) => PayoutMethod.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PayoutMethodPage", json);
    return json;
  }
}

final class TicketUpdate {
  const TicketUpdate({required this.status, this.assignedStaffId, this.message, this.attachmentIds});
  final String status;
  final String? assignedStaffId;
  final String? message;
  final List<String>? attachmentIds;
  factory TicketUpdate.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TicketUpdate", json);
    return TicketUpdate(
    status: json["status"] as String,
    assignedStaffId: json["assignedStaffId"] == null ? null : json["assignedStaffId"] as String,
    message: json["message"] == null ? null : json["message"] as String,
    attachmentIds: json["attachmentIds"] == null ? null : (json["attachmentIds"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "status": status,
    if (assignedStaffId != null) "assignedStaffId": assignedStaffId!,
    if (message != null) "message": message!,
    if (attachmentIds != null) "attachmentIds": attachmentIds!.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("TicketUpdate", json);
    return json;
  }
}

final class IncidentDecision {
  const IncidentDecision({required this.decision, this.assignedStaffId, required this.reasonCode, this.notes});
  final String decision;
  final String? assignedStaffId;
  final String reasonCode;
  final String? notes;
  factory IncidentDecision.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("IncidentDecision", json);
    return IncidentDecision(
    decision: json["decision"] as String,
    assignedStaffId: json["assignedStaffId"] == null ? null : json["assignedStaffId"] as String,
    reasonCode: json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "decision": decision,
    if (assignedStaffId != null) "assignedStaffId": assignedStaffId!,
    "reasonCode": reasonCode,
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("IncidentDecision", json);
    return json;
  }
}

final class IncidentAssignment {
  const IncidentAssignment({required this.staffId, this.reasonCode});
  final String staffId;
  final String? reasonCode;
  factory IncidentAssignment.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("IncidentAssignment", json);
    return IncidentAssignment(
    staffId: json["staffId"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "staffId": staffId,
    if (reasonCode != null) "reasonCode": reasonCode!,
  };
    WireValidator.requireValid("IncidentAssignment", json);
    return json;
  }
}

final class NoticePreview {
  const NoticePreview({required this.recipientCount, this.cityId, required this.audience, this.scheduledAt, required this.id, required this.expiresAt});
  final int recipientCount;
  final String? cityId;
  final String audience;
  final DateTime? scheduledAt;
  final String id;
  final DateTime expiresAt;
  factory NoticePreview.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("NoticePreview", json);
    return NoticePreview(
    recipientCount: json["recipientCount"] as int,
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
    audience: json["audience"] as String,
    scheduledAt: json["scheduledAt"] == null ? null : DateTime.parse(json["scheduledAt"] as String),
    id: json["id"] as String,
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "recipientCount": recipientCount,
    if (cityId != null) "cityId": cityId!,
    "audience": audience,
    if (scheduledAt != null) "scheduledAt": scheduledAt!.toUtc().toIso8601String(),
    "id": id,
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("NoticePreview", json);
    return json;
  }
}

final class StaffRole {
  const StaffRole({required this.id, required this.name, required this.permissions, required this.version, this.description});
  final String id;
  final String name;
  final List<String> permissions;
  final int version;
  final String? description;
  factory StaffRole.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffRole", json);
    return StaffRole(
    id: json["id"] as String,
    name: json["name"] as String,
    permissions: (json["permissions"] as List<dynamic>).map((e) => e as String).toList(growable: false),
    version: json["version"] as int,
    description: json["description"] == null ? null : json["description"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "name": name,
    "permissions": permissions.map((e) => e).toList(growable: false),
    "version": version,
    if (description != null) "description": description!,
  };
    WireValidator.requireValid("StaffRole", json);
    return json;
  }
}

final class StaffRoleInput {
  const StaffRoleInput({required this.name, required this.permissions});
  final String name;
  final List<String> permissions;
  factory StaffRoleInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffRoleInput", json);
    return StaffRoleInput(
    name: json["name"] as String,
    permissions: (json["permissions"] as List<dynamic>).map((e) => e as String).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "name": name,
    "permissions": permissions.map((e) => e).toList(growable: false),
  };
    WireValidator.requireValid("StaffRoleInput", json);
    return json;
  }
}

final class SecurityPolicy {
  const SecurityPolicy({required this.staffMfaRequired, required this.sessionMinutes, required this.maxLoginAttempts, required this.financialApprovalRequired, required this.version});
  final bool staffMfaRequired;
  final int sessionMinutes;
  final int maxLoginAttempts;
  final bool financialApprovalRequired;
  final int version;
  factory SecurityPolicy.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SecurityPolicy", json);
    return SecurityPolicy(
    staffMfaRequired: json["staffMfaRequired"] as bool,
    sessionMinutes: json["sessionMinutes"] as int,
    maxLoginAttempts: json["maxLoginAttempts"] as int,
    financialApprovalRequired: json["financialApprovalRequired"] as bool,
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "staffMfaRequired": staffMfaRequired,
    "sessionMinutes": sessionMinutes,
    "maxLoginAttempts": maxLoginAttempts,
    "financialApprovalRequired": financialApprovalRequired,
    "version": version,
  };
    WireValidator.requireValid("SecurityPolicy", json);
    return json;
  }
}

final class SecurityPolicyInput {
  const SecurityPolicyInput({required this.staffMfaRequired, required this.sessionMinutes, required this.maxLoginAttempts, required this.financialApprovalRequired});
  final bool staffMfaRequired;
  final int sessionMinutes;
  final int maxLoginAttempts;
  final bool financialApprovalRequired;
  factory SecurityPolicyInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SecurityPolicyInput", json);
    return SecurityPolicyInput(
    staffMfaRequired: json["staffMfaRequired"] as bool,
    sessionMinutes: json["sessionMinutes"] as int,
    maxLoginAttempts: json["maxLoginAttempts"] as int,
    financialApprovalRequired: json["financialApprovalRequired"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "staffMfaRequired": staffMfaRequired,
    "sessionMinutes": sessionMinutes,
    "maxLoginAttempts": maxLoginAttempts,
    "financialApprovalRequired": financialApprovalRequired,
  };
    WireValidator.requireValid("SecurityPolicyInput", json);
    return json;
  }
}

final class ReportSummary {
  const ReportSummary({required this.kind, required this.metrics, required this.series, required this.from, required this.to});
  final String kind;
  final List<Metric> metrics;
  final List<Metric> series;
  final DateTime from;
  final DateTime to;
  factory ReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReportSummary", json);
    return ReportSummary(
    kind: json["kind"] as String,
    metrics: (json["metrics"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    series: (json["series"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "kind": kind,
    "metrics": metrics.map((e) => e.toJson()).toList(growable: false),
    "series": series.map((e) => e.toJson()).toList(growable: false),
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ReportSummary", json);
    return json;
  }
}

final class DemandForecast {
  const DemandForecast({required this.cityId, required this.zones, this.peakFrom, this.peakTo, required this.recommendedCaptainCount, required this.generatedAt, required this.forecastZones, required this.historicalDaily});
  final String cityId;
  final List<ZoneDemand> zones;
  final DateTime? peakFrom;
  final DateTime? peakTo;
  final int recommendedCaptainCount;
  final DateTime generatedAt;
  final List<ForecastZone> forecastZones;
  final List<DailyEarnings> historicalDaily;
  factory DemandForecast.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DemandForecast", json);
    return DemandForecast(
    cityId: json["cityId"] as String,
    zones: (json["zones"] as List<dynamic>).map((e) => ZoneDemand.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    peakFrom: json["peakFrom"] == null ? null : DateTime.parse(json["peakFrom"] as String),
    peakTo: json["peakTo"] == null ? null : DateTime.parse(json["peakTo"] as String),
    recommendedCaptainCount: json["recommendedCaptainCount"] as int,
    generatedAt: DateTime.parse(json["generatedAt"] as String),
    forecastZones: (json["forecastZones"] as List<dynamic>).map((e) => ForecastZone.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    historicalDaily: (json["historicalDaily"] as List<dynamic>).map((e) => DailyEarnings.fromJson(e as Map<String, dynamic>)).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "cityId": cityId,
    "zones": zones.map((e) => e.toJson()).toList(growable: false),
    if (peakFrom != null) "peakFrom": peakFrom!.toUtc().toIso8601String(),
    if (peakTo != null) "peakTo": peakTo!.toUtc().toIso8601String(),
    "recommendedCaptainCount": recommendedCaptainCount,
    "generatedAt": generatedAt.toUtc().toIso8601String(),
    "forecastZones": forecastZones.map((e) => e.toJson()).toList(growable: false),
    "historicalDaily": historicalDaily.map((e) => e.toJson()).toList(growable: false),
  };
    WireValidator.requireValid("DemandForecast", json);
    return json;
  }
}

final class ServiceStatus {
  const ServiceStatus({required this.serviceName, required this.status});
  final String serviceName;
  final String status;
  factory ServiceStatus.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ServiceStatus", json);
    return ServiceStatus(
    serviceName: json["serviceName"] as String,
    status: json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "serviceName": serviceName,
    "status": status,
  };
    WireValidator.requireValid("ServiceStatus", json);
    return json;
  }
}

final class AuditDetail {
  const AuditDetail({required this.event, required this.actorDisplayName, this.previousValue, this.newValue});
  final AuditEvent event;
  final String actorDisplayName;
  final String? previousValue;
  final String? newValue;
  factory AuditDetail.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AuditDetail", json);
    return AuditDetail(
    event: AuditEvent.fromJson(json["event"] as Map<String, dynamic>),
    actorDisplayName: json["actorDisplayName"] as String,
    previousValue: json["previousValue"] == null ? null : json["previousValue"] as String,
    newValue: json["newValue"] == null ? null : json["newValue"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "event": event.toJson(),
    "actorDisplayName": actorDisplayName,
    if (previousValue != null) "previousValue": previousValue!,
    if (newValue != null) "newValue": newValue!,
  };
    WireValidator.requireValid("AuditDetail", json);
    return json;
  }
}

final class StaffRolePage {
  const StaffRolePage({required this.items, this.nextCursor});
  final List<StaffRole> items;
  final String? nextCursor;
  factory StaffRolePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("StaffRolePage", json);
    return StaffRolePage(
    items: (json["items"] as List<dynamic>).map((e) => StaffRole.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("StaffRolePage", json);
    return json;
  }
}

final class TripStatusEventPage {
  const TripStatusEventPage({required this.items, this.nextCursor});
  final List<TripStatusEvent> items;
  final String? nextCursor;
  factory TripStatusEventPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripStatusEventPage", json);
    return TripStatusEventPage(
    items: (json["items"] as List<dynamic>).map((e) => TripStatusEvent.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("TripStatusEventPage", json);
    return json;
  }
}

final class OperationsDashboard {
  const OperationsDashboard({required this.cityId, required this.cityName, required this.generatedAt, required this.todayTrips, required this.tripChangeBasisPoints, required this.todayRevenue, required this.revenueChangeBasisPoints, required this.availableCaptains, required this.pendingTrips, required this.openAlerts, required this.pendingCaptainReviews, required this.daily});
  final String cityId;
  final String cityName;
  final DateTime generatedAt;
  final int todayTrips;
  final int tripChangeBasisPoints;
  final Money todayRevenue;
  final int revenueChangeBasisPoints;
  final int availableCaptains;
  final int pendingTrips;
  final int openAlerts;
  final int pendingCaptainReviews;
  final List<DailyEarnings> daily;
  factory OperationsDashboard.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("OperationsDashboard", json);
    return OperationsDashboard(
    cityId: json["cityId"] as String,
    cityName: json["cityName"] as String,
    generatedAt: DateTime.parse(json["generatedAt"] as String),
    todayTrips: json["todayTrips"] as int,
    tripChangeBasisPoints: json["tripChangeBasisPoints"] as int,
    todayRevenue: Money.fromJson(json["todayRevenue"] as Map<String, dynamic>),
    revenueChangeBasisPoints: json["revenueChangeBasisPoints"] as int,
    availableCaptains: json["availableCaptains"] as int,
    pendingTrips: json["pendingTrips"] as int,
    openAlerts: json["openAlerts"] as int,
    pendingCaptainReviews: json["pendingCaptainReviews"] as int,
    daily: (json["daily"] as List<dynamic>).map((e) => DailyEarnings.fromJson(e as Map<String, dynamic>)).toList(growable: false),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "cityId": cityId,
    "cityName": cityName,
    "generatedAt": generatedAt.toUtc().toIso8601String(),
    "todayTrips": todayTrips,
    "tripChangeBasisPoints": tripChangeBasisPoints,
    "todayRevenue": todayRevenue.toJson(),
    "revenueChangeBasisPoints": revenueChangeBasisPoints,
    "availableCaptains": availableCaptains,
    "pendingTrips": pendingTrips,
    "openAlerts": openAlerts,
    "pendingCaptainReviews": pendingCaptainReviews,
    "daily": daily.map((e) => e.toJson()).toList(growable: false),
  };
    WireValidator.requireValid("OperationsDashboard", json);
    return json;
  }
}

final class AnalyticsSummary {
  const AnalyticsSummary({required this.completionBasisPoints, required this.completionChangeBasisPoints, required this.averageWaitSeconds, required this.waitChangeSeconds, required this.cancellationBasisPoints, required this.cancellationChangeBasisPoints, required this.satisfactionRating, required this.daily, this.peakFrom, this.peakTo});
  final int completionBasisPoints;
  final int completionChangeBasisPoints;
  final int averageWaitSeconds;
  final int waitChangeSeconds;
  final int cancellationBasisPoints;
  final int cancellationChangeBasisPoints;
  final double satisfactionRating;
  final List<Metric> daily;
  final DateTime? peakFrom;
  final DateTime? peakTo;
  factory AnalyticsSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("AnalyticsSummary", json);
    return AnalyticsSummary(
    completionBasisPoints: json["completionBasisPoints"] as int,
    completionChangeBasisPoints: json["completionChangeBasisPoints"] as int,
    averageWaitSeconds: json["averageWaitSeconds"] as int,
    waitChangeSeconds: json["waitChangeSeconds"] as int,
    cancellationBasisPoints: json["cancellationBasisPoints"] as int,
    cancellationChangeBasisPoints: json["cancellationChangeBasisPoints"] as int,
    satisfactionRating: (json["satisfactionRating"] as num).toDouble(),
    daily: (json["daily"] as List<dynamic>).map((e) => Metric.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    peakFrom: json["peakFrom"] == null ? null : DateTime.parse(json["peakFrom"] as String),
    peakTo: json["peakTo"] == null ? null : DateTime.parse(json["peakTo"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "completionBasisPoints": completionBasisPoints,
    "completionChangeBasisPoints": completionChangeBasisPoints,
    "averageWaitSeconds": averageWaitSeconds,
    "waitChangeSeconds": waitChangeSeconds,
    "cancellationBasisPoints": cancellationBasisPoints,
    "cancellationChangeBasisPoints": cancellationChangeBasisPoints,
    "satisfactionRating": satisfactionRating,
    "daily": daily.map((e) => e.toJson()).toList(growable: false),
    if (peakFrom != null) "peakFrom": peakFrom!.toUtc().toIso8601String(),
    if (peakTo != null) "peakTo": peakTo!.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("AnalyticsSummary", json);
    return json;
  }
}

final class FinancialDashboard {
  const FinancialDashboard({required this.revenue, required this.commission, required this.cash, required this.electronic, required this.cashBasisPoints, required this.electronicBasisPoints, required this.daily, required this.pendingSettlement, required this.paidSettlement, required this.reconciliationMismatchCount, required this.failedPayments, required this.pendingRefunds});
  final Money revenue;
  final Money commission;
  final Money cash;
  final Money electronic;
  final int cashBasisPoints;
  final int electronicBasisPoints;
  final List<DailyEarnings> daily;
  final Money pendingSettlement;
  final Money paidSettlement;
  final int reconciliationMismatchCount;
  final int failedPayments;
  final int pendingRefunds;
  factory FinancialDashboard.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FinancialDashboard", json);
    return FinancialDashboard(
    revenue: Money.fromJson(json["revenue"] as Map<String, dynamic>),
    commission: Money.fromJson(json["commission"] as Map<String, dynamic>),
    cash: Money.fromJson(json["cash"] as Map<String, dynamic>),
    electronic: Money.fromJson(json["electronic"] as Map<String, dynamic>),
    cashBasisPoints: json["cashBasisPoints"] as int,
    electronicBasisPoints: json["electronicBasisPoints"] as int,
    daily: (json["daily"] as List<dynamic>).map((e) => DailyEarnings.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    pendingSettlement: Money.fromJson(json["pendingSettlement"] as Map<String, dynamic>),
    paidSettlement: Money.fromJson(json["paidSettlement"] as Map<String, dynamic>),
    reconciliationMismatchCount: json["reconciliationMismatchCount"] as int,
    failedPayments: json["failedPayments"] as int,
    pendingRefunds: json["pendingRefunds"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "revenue": revenue.toJson(),
    "commission": commission.toJson(),
    "cash": cash.toJson(),
    "electronic": electronic.toJson(),
    "cashBasisPoints": cashBasisPoints,
    "electronicBasisPoints": electronicBasisPoints,
    "daily": daily.map((e) => e.toJson()).toList(growable: false),
    "pendingSettlement": pendingSettlement.toJson(),
    "paidSettlement": paidSettlement.toJson(),
    "reconciliationMismatchCount": reconciliationMismatchCount,
    "failedPayments": failedPayments,
    "pendingRefunds": pendingRefunds,
  };
    WireValidator.requireValid("FinancialDashboard", json);
    return json;
  }
}

final class TripReportSummary {
  const TripReportSummary({required this.totalTrips, required this.completedTrips, required this.completedBasisPoints, required this.cancelledTrips, required this.cancelledBasisPoints, required this.averagePickupSeconds, required this.averageFare, this.topCityName});
  final int totalTrips;
  final int completedTrips;
  final int completedBasisPoints;
  final int cancelledTrips;
  final int cancelledBasisPoints;
  final int averagePickupSeconds;
  final Money averageFare;
  final String? topCityName;
  factory TripReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripReportSummary", json);
    return TripReportSummary(
    totalTrips: json["totalTrips"] as int,
    completedTrips: json["completedTrips"] as int,
    completedBasisPoints: json["completedBasisPoints"] as int,
    cancelledTrips: json["cancelledTrips"] as int,
    cancelledBasisPoints: json["cancelledBasisPoints"] as int,
    averagePickupSeconds: json["averagePickupSeconds"] as int,
    averageFare: Money.fromJson(json["averageFare"] as Map<String, dynamic>),
    topCityName: json["topCityName"] == null ? null : json["topCityName"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "totalTrips": totalTrips,
    "completedTrips": completedTrips,
    "completedBasisPoints": completedBasisPoints,
    "cancelledTrips": cancelledTrips,
    "cancelledBasisPoints": cancelledBasisPoints,
    "averagePickupSeconds": averagePickupSeconds,
    "averageFare": averageFare.toJson(),
    if (topCityName != null) "topCityName": topCityName!,
  };
    WireValidator.requireValid("TripReportSummary", json);
    return json;
  }
}

final class RevenueReportSummary {
  const RevenueReportSummary({required this.grossRevenue, required this.commission, required this.captainPayable, required this.electronicBasisPoints, required this.cashBasisPoints, required this.refunds});
  final Money grossRevenue;
  final Money commission;
  final Money captainPayable;
  final int electronicBasisPoints;
  final int cashBasisPoints;
  final Money refunds;
  factory RevenueReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RevenueReportSummary", json);
    return RevenueReportSummary(
    grossRevenue: Money.fromJson(json["grossRevenue"] as Map<String, dynamic>),
    commission: Money.fromJson(json["commission"] as Map<String, dynamic>),
    captainPayable: Money.fromJson(json["captainPayable"] as Map<String, dynamic>),
    electronicBasisPoints: json["electronicBasisPoints"] as int,
    cashBasisPoints: json["cashBasisPoints"] as int,
    refunds: Money.fromJson(json["refunds"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "grossRevenue": grossRevenue.toJson(),
    "commission": commission.toJson(),
    "captainPayable": captainPayable.toJson(),
    "electronicBasisPoints": electronicBasisPoints,
    "cashBasisPoints": cashBasisPoints,
    "refunds": refunds.toJson(),
  };
    WireValidator.requireValid("RevenueReportSummary", json);
    return json;
  }
}

final class CaptainReportSummary {
  const CaptainReportSummary({required this.activeCaptains, required this.averageAcceptanceBasisPoints, required this.averageCancellationBasisPoints, required this.averageRating, required this.averageOnlineMinutes});
  final int activeCaptains;
  final int averageAcceptanceBasisPoints;
  final int averageCancellationBasisPoints;
  final double averageRating;
  final double averageOnlineMinutes;
  factory CaptainReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainReportSummary", json);
    return CaptainReportSummary(
    activeCaptains: json["activeCaptains"] as int,
    averageAcceptanceBasisPoints: json["averageAcceptanceBasisPoints"] as int,
    averageCancellationBasisPoints: json["averageCancellationBasisPoints"] as int,
    averageRating: (json["averageRating"] as num).toDouble(),
    averageOnlineMinutes: (json["averageOnlineMinutes"] as num).toDouble(),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "activeCaptains": activeCaptains,
    "averageAcceptanceBasisPoints": averageAcceptanceBasisPoints,
    "averageCancellationBasisPoints": averageCancellationBasisPoints,
    "averageRating": averageRating,
    "averageOnlineMinutes": averageOnlineMinutes,
  };
    WireValidator.requireValid("CaptainReportSummary", json);
    return json;
  }
}

final class RiderReportSummary {
  const RiderReportSummary({required this.activeRiders, required this.newRiders, required this.retentionBasisPoints, required this.averageTrips, required this.complaints});
  final int activeRiders;
  final int newRiders;
  final int retentionBasisPoints;
  final double averageTrips;
  final int complaints;
  factory RiderReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RiderReportSummary", json);
    return RiderReportSummary(
    activeRiders: json["activeRiders"] as int,
    newRiders: json["newRiders"] as int,
    retentionBasisPoints: json["retentionBasisPoints"] as int,
    averageTrips: (json["averageTrips"] as num).toDouble(),
    complaints: json["complaints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "activeRiders": activeRiders,
    "newRiders": newRiders,
    "retentionBasisPoints": retentionBasisPoints,
    "averageTrips": averageTrips,
    "complaints": complaints,
  };
    WireValidator.requireValid("RiderReportSummary", json);
    return json;
  }
}

final class PaymentReportSummary {
  const PaymentReportSummary({required this.successBasisPoints, required this.pendingCount, required this.failedCount, required this.refunds, required this.reconciliationMismatchCount});
  final int successBasisPoints;
  final int pendingCount;
  final int failedCount;
  final Money refunds;
  final int reconciliationMismatchCount;
  factory PaymentReportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentReportSummary", json);
    return PaymentReportSummary(
    successBasisPoints: json["successBasisPoints"] as int,
    pendingCount: json["pendingCount"] as int,
    failedCount: json["failedCount"] as int,
    refunds: Money.fromJson(json["refunds"] as Map<String, dynamic>),
    reconciliationMismatchCount: json["reconciliationMismatchCount"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "successBasisPoints": successBasisPoints,
    "pendingCount": pendingCount,
    "failedCount": failedCount,
    "refunds": refunds.toJson(),
    "reconciliationMismatchCount": reconciliationMismatchCount,
  };
    WireValidator.requireValid("PaymentReportSummary", json);
    return json;
  }
}

final class FleetManagementSummary {
  const FleetManagementSummary({required this.availableCaptains, required this.pendingCaptains, required this.suspendedCaptains, required this.averageRating, required this.expiredDocumentVehicles});
  final int availableCaptains;
  final int pendingCaptains;
  final int suspendedCaptains;
  final double averageRating;
  final int expiredDocumentVehicles;
  factory FleetManagementSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FleetManagementSummary", json);
    return FleetManagementSummary(
    availableCaptains: json["availableCaptains"] as int,
    pendingCaptains: json["pendingCaptains"] as int,
    suspendedCaptains: json["suspendedCaptains"] as int,
    averageRating: (json["averageRating"] as num).toDouble(),
    expiredDocumentVehicles: json["expiredDocumentVehicles"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "availableCaptains": availableCaptains,
    "pendingCaptains": pendingCaptains,
    "suspendedCaptains": suspendedCaptains,
    "averageRating": averageRating,
    "expiredDocumentVehicles": expiredDocumentVehicles,
  };
    WireValidator.requireValid("FleetManagementSummary", json);
    return json;
  }
}

final class VehicleCategoryCount {
  const VehicleCategoryCount({required this.categoryId, required this.categoryName, required this.vehicleCount});
  final String categoryId;
  final String categoryName;
  final int vehicleCount;
  factory VehicleCategoryCount.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleCategoryCount", json);
    return VehicleCategoryCount(
    categoryId: json["categoryId"] as String,
    categoryName: json["categoryName"] as String,
    vehicleCount: json["vehicleCount"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "categoryId": categoryId,
    "categoryName": categoryName,
    "vehicleCount": vehicleCount,
  };
    WireValidator.requireValid("VehicleCategoryCount", json);
    return json;
  }
}

final class VehicleFleetSummary {
  const VehicleFleetSummary({required this.categories, required this.expiredDocumentVehicles});
  final List<VehicleCategoryCount> categories;
  final int expiredDocumentVehicles;
  factory VehicleFleetSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleFleetSummary", json);
    return VehicleFleetSummary(
    categories: (json["categories"] as List<dynamic>).map((e) => VehicleCategoryCount.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    expiredDocumentVehicles: json["expiredDocumentVehicles"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "categories": categories.map((e) => e.toJson()).toList(growable: false),
    "expiredDocumentVehicles": expiredDocumentVehicles,
  };
    WireValidator.requireValid("VehicleFleetSummary", json);
    return json;
  }
}

final class SafetySummary {
  const SafetySummary({required this.activeSos, required this.routeDeviationAlerts, required this.suspectedFraud});
  final int activeSos;
  final int routeDeviationAlerts;
  final int suspectedFraud;
  factory SafetySummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SafetySummary", json);
    return SafetySummary(
    activeSos: json["activeSos"] as int,
    routeDeviationAlerts: json["routeDeviationAlerts"] as int,
    suspectedFraud: json["suspectedFraud"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "activeSos": activeSos,
    "routeDeviationAlerts": routeDeviationAlerts,
    "suspectedFraud": suspectedFraud,
  };
    WireValidator.requireValid("SafetySummary", json);
    return json;
  }
}

final class SupportSummary {
  const SupportSummary({required this.closedThisWeek});
  final int closedThisWeek;
  factory SupportSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SupportSummary", json);
    return SupportSummary(
    closedThisWeek: json["closedThisWeek"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "closedThisWeek": closedThisWeek,
  };
    WireValidator.requireValid("SupportSummary", json);
    return json;
  }
}

final class ProviderPaymentSummary {
  const ProviderPaymentSummary({required this.providerName, required this.amount, required this.status});
  final String providerName;
  final Money amount;
  final String status;
  factory ProviderPaymentSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ProviderPaymentSummary", json);
    return ProviderPaymentSummary(
    providerName: json["providerName"] as String,
    amount: Money.fromJson(json["amount"] as Map<String, dynamic>),
    status: json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "providerName": providerName,
    "amount": amount.toJson(),
    "status": status,
  };
    WireValidator.requireValid("ProviderPaymentSummary", json);
    return json;
  }
}

final class PaymentOperationsSummary {
  const PaymentOperationsSummary({required this.providers, required this.failedCount, required this.refundCount});
  final List<ProviderPaymentSummary> providers;
  final int failedCount;
  final int refundCount;
  factory PaymentOperationsSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentOperationsSummary", json);
    return PaymentOperationsSummary(
    providers: (json["providers"] as List<dynamic>).map((e) => ProviderPaymentSummary.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    failedCount: json["failedCount"] as int,
    refundCount: json["refundCount"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "providers": providers.map((e) => e.toJson()).toList(growable: false),
    "failedCount": failedCount,
    "refundCount": refundCount,
  };
    WireValidator.requireValid("PaymentOperationsSummary", json);
    return json;
  }
}

final class ForecastZone {
  const ForecastZone({required this.zoneId, required this.zoneName, required this.demand, required this.peakAt});
  final String zoneId;
  final String zoneName;
  final String demand;
  final DateTime peakAt;
  factory ForecastZone.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ForecastZone", json);
    return ForecastZone(
    zoneId: json["zoneId"] as String,
    zoneName: json["zoneName"] as String,
    demand: json["demand"] as String,
    peakAt: DateTime.parse(json["peakAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "zoneId": zoneId,
    "zoneName": zoneName,
    "demand": demand,
    "peakAt": peakAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("ForecastZone", json);
    return json;
  }
}

final class CaptainAdminSummary {
  const CaptainAdminSummary({required this.captain, required this.acceptanceBasisPoints, required this.payable});
  final Captain captain;
  final int acceptanceBasisPoints;
  final Money payable;
  factory CaptainAdminSummary.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("CaptainAdminSummary", json);
    return CaptainAdminSummary(
    captain: Captain.fromJson(json["captain"] as Map<String, dynamic>),
    acceptanceBasisPoints: json["acceptanceBasisPoints"] as int,
    payable: Money.fromJson(json["payable"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "captain": captain.toJson(),
    "acceptanceBasisPoints": acceptanceBasisPoints,
    "payable": payable.toJson(),
  };
    WireValidator.requireValid("CaptainAdminSummary", json);
    return json;
  }
}

final class ReportFilter {
  const ReportFilter({required this.from, required this.to, this.cityId, this.categoryId, this.paymentMethodId, this.status});
  final DateTime from;
  final DateTime to;
  final String? cityId;
  final String? categoryId;
  final String? paymentMethodId;
  final String? status;
  factory ReportFilter.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ReportFilter", json);
    return ReportFilter(
    from: DateTime.parse(json["from"] as String),
    to: DateTime.parse(json["to"] as String),
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
    categoryId: json["categoryId"] == null ? null : json["categoryId"] as String,
    paymentMethodId: json["paymentMethodId"] == null ? null : json["paymentMethodId"] as String,
    status: json["status"] == null ? null : json["status"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "from": from.toUtc().toIso8601String(),
    "to": to.toUtc().toIso8601String(),
    if (cityId != null) "cityId": cityId!,
    if (categoryId != null) "categoryId": categoryId!,
    if (paymentMethodId != null) "paymentMethodId": paymentMethodId!,
    if (status != null) "status": status!,
  };
    WireValidator.requireValid("ReportFilter", json);
    return json;
  }
}

final class ContactTarget {
  const ContactTarget({required this.party});
  final String party;
  factory ContactTarget.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ContactTarget", json);
    return ContactTarget(
    party: json["party"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "party": party,
  };
    WireValidator.requireValid("ContactTarget", json);
    return json;
  }
}

final class MapContext {
  const MapContext({required this.cityId, required this.cityName, this.streetName, this.districtName, required this.point});
  final String cityId;
  final String cityName;
  final String? streetName;
  final String? districtName;
  final GeoPoint point;
  factory MapContext.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("MapContext", json);
    return MapContext(
    cityId: json["cityId"] as String,
    cityName: json["cityName"] as String,
    streetName: json["streetName"] == null ? null : json["streetName"] as String,
    districtName: json["districtName"] == null ? null : json["districtName"] as String,
    point: GeoPoint.fromJson(json["point"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "cityId": cityId,
    "cityName": cityName,
    if (streetName != null) "streetName": streetName!,
    if (districtName != null) "districtName": districtName!,
    "point": point.toJson(),
  };
    WireValidator.requireValid("MapContext", json);
    return json;
  }
}

final class SupportContact {
  const SupportContact({this.phone, this.uri});
  final String? phone;
  final String? uri;
  factory SupportContact.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SupportContact", json);
    return SupportContact(
    phone: json["phone"] == null ? null : json["phone"] as String,
    uri: json["uri"] == null ? null : json["uri"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    if (phone != null) "phone": phone!,
    if (uri != null) "uri": uri!,
  };
    WireValidator.requireValid("SupportContact", json);
    return json;
  }
}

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

final class PricingRuleInput {
  const PricingRuleInput({required this.baseFare, required this.perKm, required this.perMinute, required this.minimumFare, required this.waitingPerMinute, required this.peakMultiplierBasisPoints, required this.commissionBasisPoints, required this.effectiveFrom, required this.enabled});
  final Money baseFare;
  final Money perKm;
  final Money perMinute;
  final Money minimumFare;
  final Money waitingPerMinute;
  final int peakMultiplierBasisPoints;
  final int commissionBasisPoints;
  final DateTime effectiveFrom;
  final bool enabled;
  factory PricingRuleInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PricingRuleInput", json);
    return PricingRuleInput(
    baseFare: Money.fromJson(json["baseFare"] as Map<String, dynamic>),
    perKm: Money.fromJson(json["perKm"] as Map<String, dynamic>),
    perMinute: Money.fromJson(json["perMinute"] as Map<String, dynamic>),
    minimumFare: Money.fromJson(json["minimumFare"] as Map<String, dynamic>),
    waitingPerMinute: Money.fromJson(json["waitingPerMinute"] as Map<String, dynamic>),
    peakMultiplierBasisPoints: json["peakMultiplierBasisPoints"] as int,
    commissionBasisPoints: json["commissionBasisPoints"] as int,
    effectiveFrom: DateTime.parse(json["effectiveFrom"] as String),
    enabled: json["enabled"] as bool,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "baseFare": baseFare.toJson(),
    "perKm": perKm.toJson(),
    "perMinute": perMinute.toJson(),
    "minimumFare": minimumFare.toJson(),
    "waitingPerMinute": waitingPerMinute.toJson(),
    "peakMultiplierBasisPoints": peakMultiplierBasisPoints,
    "commissionBasisPoints": commissionBasisPoints,
    "effectiveFrom": effectiveFrom.toUtc().toIso8601String(),
    "enabled": enabled,
  };
    WireValidator.requireValid("PricingRuleInput", json);
    return json;
  }
}

final class DispatchRuleInput {
  const DispatchRuleInput({required this.radiusMeters, required this.offerTimeoutSeconds, required this.maxAttempts, required this.etaWeightBasisPoints, required this.distanceWeightBasisPoints, required this.ratingWeightBasisPoints, required this.fairnessWeightBasisPoints});
  final int radiusMeters;
  final int offerTimeoutSeconds;
  final int maxAttempts;
  final int etaWeightBasisPoints;
  final int distanceWeightBasisPoints;
  final int ratingWeightBasisPoints;
  final int fairnessWeightBasisPoints;
  factory DispatchRuleInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("DispatchRuleInput", json);
    return DispatchRuleInput(
    radiusMeters: json["radiusMeters"] as int,
    offerTimeoutSeconds: json["offerTimeoutSeconds"] as int,
    maxAttempts: json["maxAttempts"] as int,
    etaWeightBasisPoints: json["etaWeightBasisPoints"] as int,
    distanceWeightBasisPoints: json["distanceWeightBasisPoints"] as int,
    ratingWeightBasisPoints: json["ratingWeightBasisPoints"] as int,
    fairnessWeightBasisPoints: json["fairnessWeightBasisPoints"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "radiusMeters": radiusMeters,
    "offerTimeoutSeconds": offerTimeoutSeconds,
    "maxAttempts": maxAttempts,
    "etaWeightBasisPoints": etaWeightBasisPoints,
    "distanceWeightBasisPoints": distanceWeightBasisPoints,
    "ratingWeightBasisPoints": ratingWeightBasisPoints,
    "fairnessWeightBasisPoints": fairnessWeightBasisPoints,
  };
    WireValidator.requireValid("DispatchRuleInput", json);
    return json;
  }
}

final class RiderAdminSummaryPage {
  const RiderAdminSummaryPage({required this.items, this.nextCursor});
  final List<RiderAdminSummary> items;
  final String? nextCursor;
  factory RiderAdminSummaryPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RiderAdminSummaryPage", json);
    return RiderAdminSummaryPage(
    items: (json["items"] as List<dynamic>).map((e) => RiderAdminSummary.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("RiderAdminSummaryPage", json);
    return json;
  }
}

final class FieldError {
  const FieldError({required this.field, required this.code, this.message});
  final String field;
  final String code;
  final String? message;
  factory FieldError.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("FieldError", json);
    return FieldError(
    field: json["field"] as String,
    code: json["code"] as String,
    message: json["message"] == null ? null : json["message"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "field": field,
    "code": code,
    if (message != null) "message": message!,
  };
    WireValidator.requireValid("FieldError", json);
    return json;
  }
}

final class RouteGeometry {
  const RouteGeometry({required this.points, required this.distanceMeters, required this.durationSeconds, required this.calculatedAt});
  final List<GeoPoint> points;
  final int distanceMeters;
  final int durationSeconds;
  final DateTime calculatedAt;
  factory RouteGeometry.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RouteGeometry", json);
    return RouteGeometry(
    points: (json["points"] as List<dynamic>).map((e) => GeoPoint.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    distanceMeters: json["distanceMeters"] as int,
    durationSeconds: json["durationSeconds"] as int,
    calculatedAt: DateTime.parse(json["calculatedAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "points": points.map((e) => e.toJson()).toList(growable: false),
    "distanceMeters": distanceMeters,
    "durationSeconds": durationSeconds,
    "calculatedAt": calculatedAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("RouteGeometry", json);
    return json;
  }
}

final class TripRoute {
  const TripRoute({required this.tripId, required this.route, required this.remainingDistanceMeters, required this.remainingSeconds, required this.version});
  final String tripId;
  final RouteGeometry route;
  final int remainingDistanceMeters;
  final int remainingSeconds;
  final int version;
  factory TripRoute.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripRoute", json);
    return TripRoute(
    tripId: json["tripId"] as String,
    route: RouteGeometry.fromJson(json["route"] as Map<String, dynamic>),
    remainingDistanceMeters: json["remainingDistanceMeters"] as int,
    remainingSeconds: json["remainingSeconds"] as int,
    version: json["version"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "route": route.toJson(),
    "remainingDistanceMeters": remainingDistanceMeters,
    "remainingSeconds": remainingSeconds,
    "version": version,
  };
    WireValidator.requireValid("TripRoute", json);
    return json;
  }
}

final class UploadHeader {
  const UploadHeader({required this.name, required this.value});
  final String name;
  final String value;
  factory UploadHeader.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("UploadHeader", json);
    return UploadHeader(
    name: json["name"] as String,
    value: json["value"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "name": name,
    "value": value,
  };
    WireValidator.requireValid("UploadHeader", json);
    return json;
  }
}

final class UploadState {
  const UploadState({required this.uploadId, required this.status, this.attachmentId, this.failureCode});
  final String uploadId;
  final String status;
  final String? attachmentId;
  final String? failureCode;
  factory UploadState.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("UploadState", json);
    return UploadState(
    uploadId: json["uploadId"] as String,
    status: json["status"] as String,
    attachmentId: json["attachmentId"] == null ? null : json["attachmentId"] as String,
    failureCode: json["failureCode"] == null ? null : json["failureCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "uploadId": uploadId,
    "status": status,
    if (attachmentId != null) "attachmentId": attachmentId!,
    if (failureCode != null) "failureCode": failureCode!,
  };
    WireValidator.requireValid("UploadState", json);
    return json;
  }
}

final class SharedTripSnapshot {
  const SharedTripSnapshot({required this.status, this.location, this.destination, this.etaSeconds, required this.updatedAt, required this.expiresAt});
  final String status;
  final GeoPoint? location;
  final GeoPoint? destination;
  final int? etaSeconds;
  final DateTime updatedAt;
  final DateTime expiresAt;
  factory SharedTripSnapshot.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SharedTripSnapshot", json);
    return SharedTripSnapshot(
    status: json["status"] as String,
    location: json["location"] == null ? null : GeoPoint.fromJson(json["location"] as Map<String, dynamic>),
    destination: json["destination"] == null ? null : GeoPoint.fromJson(json["destination"] as Map<String, dynamic>),
    etaSeconds: json["etaSeconds"] == null ? null : json["etaSeconds"] as int,
    updatedAt: DateTime.parse(json["updatedAt"] as String),
    expiresAt: DateTime.parse(json["expiresAt"] as String),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "status": status,
    if (location != null) "location": location!.toJson(),
    if (destination != null) "destination": destination!.toJson(),
    if (etaSeconds != null) "etaSeconds": etaSeconds!,
    "updatedAt": updatedAt.toUtc().toIso8601String(),
    "expiresAt": expiresAt.toUtc().toIso8601String(),
  };
    WireValidator.requireValid("SharedTripSnapshot", json);
    return json;
  }
}

final class ApprovalConfirmation {
  const ApprovalConfirmation({required this.decision, required this.commandDigest, this.reasonCode, this.notes});
  final String decision;
  final String commandDigest;
  final String? reasonCode;
  final String? notes;
  factory ApprovalConfirmation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("ApprovalConfirmation", json);
    return ApprovalConfirmation(
    decision: json["decision"] as String,
    commandDigest: json["commandDigest"] as String,
    reasonCode: json["reasonCode"] == null ? null : json["reasonCode"] as String,
    notes: json["notes"] == null ? null : json["notes"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "decision": decision,
    "commandDigest": commandDigest,
    if (reasonCode != null) "reasonCode": reasonCode!,
    if (notes != null) "notes": notes!,
  };
    WireValidator.requireValid("ApprovalConfirmation", json);
    return json;
  }
}

final class NoticeConfirmation {
  const NoticeConfirmation({required this.previewId});
  final String previewId;
  factory NoticeConfirmation.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("NoticeConfirmation", json);
    return NoticeConfirmation(
    previewId: json["previewId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "previewId": previewId,
  };
    WireValidator.requireValid("NoticeConfirmation", json);
    return json;
  }
}

final class RatingReceipt {
  const RatingReceipt({required this.tripId, required this.score, this.tipPayment});
  final String tripId;
  final int score;
  final PaymentIntent? tipPayment;
  factory RatingReceipt.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RatingReceipt", json);
    return RatingReceipt(
    tripId: json["tripId"] as String,
    score: json["score"] as int,
    tipPayment: json["tipPayment"] == null ? null : PaymentIntent.fromJson(json["tipPayment"] as Map<String, dynamic>),
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "tripId": tripId,
    "score": score,
    if (tipPayment != null) "tipPayment": tipPayment!.toJson(),
  };
    WireValidator.requireValid("RatingReceipt", json);
    return json;
  }
}

final class SubscriptionRequest {
  const SubscriptionRequest({required this.kind, this.resourceId});
  final String kind;
  final String? resourceId;
  factory SubscriptionRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SubscriptionRequest", json);
    return SubscriptionRequest(
    kind: json["kind"] as String,
    resourceId: json["resourceId"] == null ? null : json["resourceId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "kind": kind,
    if (resourceId != null) "resourceId": resourceId!,
  };
    WireValidator.requireValid("SubscriptionRequest", json);
    return json;
  }
}

final class SubscriptionReceipt {
  const SubscriptionReceipt({required this.streamId, required this.sequence, required this.resourceVersion});
  final String streamId;
  final int sequence;
  final int resourceVersion;
  factory SubscriptionReceipt.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SubscriptionReceipt", json);
    return SubscriptionReceipt(
    streamId: json["streamId"] as String,
    sequence: json["sequence"] as int,
    resourceVersion: json["resourceVersion"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "streamId": streamId,
    "sequence": sequence,
    "resourceVersion": resourceVersion,
  };
    WireValidator.requireValid("SubscriptionReceipt", json);
    return json;
  }
}

final class UnsubscribeRequest {
  const UnsubscribeRequest({required this.streamId});
  final String streamId;
  factory UnsubscribeRequest.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("UnsubscribeRequest", json);
    return UnsubscribeRequest(
    streamId: json["streamId"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "streamId": streamId,
  };
    WireValidator.requireValid("UnsubscribeRequest", json);
    return json;
  }
}

final class SubscriptionRevokedEvent {
  const SubscriptionRevokedEvent({required this.header, required this.reasonCode});
  final StreamEventHeader header;
  final String reasonCode;
  factory SubscriptionRevokedEvent.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("SubscriptionRevokedEvent", json);
    return SubscriptionRevokedEvent(
    header: StreamEventHeader.fromJson(json["header"] as Map<String, dynamic>),
    reasonCode: json["reasonCode"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "header": header.toJson(),
    "reasonCode": reasonCode,
  };
    WireValidator.requireValid("SubscriptionRevokedEvent", json);
    return json;
  }
}

