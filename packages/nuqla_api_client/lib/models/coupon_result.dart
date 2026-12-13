// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'money.dart';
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

