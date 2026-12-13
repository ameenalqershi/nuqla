// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
import 'payment_method.dart';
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

