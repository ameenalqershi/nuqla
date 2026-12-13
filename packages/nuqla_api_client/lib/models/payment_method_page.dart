// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'payment_method.dart';
final class PaymentMethodPage {
  const PaymentMethodPage({required this.items, this.nextCursor});
  final List<PaymentMethod> items;
  final String? nextCursor;
  factory PaymentMethodPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentMethodPage", json);
    return PaymentMethodPage(
    items: (json["items"] as List<dynamic>).map((e) => PaymentMethod.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PaymentMethodPage", json);
    return json;
  }
}

