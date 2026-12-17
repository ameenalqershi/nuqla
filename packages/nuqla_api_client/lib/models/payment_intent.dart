// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
final class PaymentIntent {
  const PaymentIntent({required this.id, required this.reference, required this.amount, required this.status, this.checkoutUrl, this.failureCode, required this.updatedAt, required this.version, this.fee, this.total, this.providerName, this.kind, this.tripId, this.refunded});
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
  final String? kind;
  final String? tripId;
  final Money? refunded;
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
    kind: json["kind"] == null ? null : json["kind"] as String,
    tripId: json["tripId"] == null ? null : json["tripId"] as String,
    refunded: json["refunded"] == null ? null : Money.fromJson(json["refunded"] as Map<String, dynamic>),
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
    if (kind != null) "kind": kind!,
    if (tripId != null) "tripId": tripId!,
    if (refunded != null) "refunded": refunded!.toJson(),
  };
    WireValidator.requireValid("PaymentIntent", json);
    return json;
  }
}

