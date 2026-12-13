// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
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

