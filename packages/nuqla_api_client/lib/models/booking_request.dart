// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'address.dart';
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

