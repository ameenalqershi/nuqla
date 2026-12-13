// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'address.dart';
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

