// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'payout_method.dart';
final class PayoutMethodPage {
  const PayoutMethodPage({required this.items, this.nextCursor});
  final List<PayoutMethod> items;
  final String? nextCursor;
  factory PayoutMethodPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PayoutMethodPage", json);
    return PayoutMethodPage(
    items: (json["items"] as List<dynamic>).map((e) => PayoutMethod.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PayoutMethodPage", json);
    return json;
  }
}

