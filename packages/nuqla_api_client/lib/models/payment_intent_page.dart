// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'payment_intent.dart';
final class PaymentIntentPage {
  const PaymentIntentPage({required this.items, this.nextCursor});
  final List<PaymentIntent> items;
  final String? nextCursor;
  factory PaymentIntentPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentIntentPage", json);
    return PaymentIntentPage(
    items: (json["items"] as List<dynamic>).map((e) => PaymentIntent.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PaymentIntentPage", json);
    return json;
  }
}

