// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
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

