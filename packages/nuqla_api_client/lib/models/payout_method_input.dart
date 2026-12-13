// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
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

