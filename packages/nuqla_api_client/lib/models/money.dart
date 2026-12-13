// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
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

