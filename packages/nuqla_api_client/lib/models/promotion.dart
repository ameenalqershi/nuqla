// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class Promotion {
  const Promotion({required this.id, required this.code, required this.title, this.discountBasisPoints, this.discountAmount, required this.validFrom, required this.validTo, required this.enabled, required this.version, this.maximumDiscount, required this.discountKind, required this.eligibility, this.cityId});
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
  final String? cityId;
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
    cityId: json["cityId"] == null ? null : json["cityId"] as String,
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
    if (cityId != null) "cityId": cityId!,
  };
    WireValidator.requireValid("Promotion", json);
    return json;
  }
}

