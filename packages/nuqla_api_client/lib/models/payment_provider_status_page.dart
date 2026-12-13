// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'payment_provider_status.dart';
final class PaymentProviderStatusPage {
  const PaymentProviderStatusPage({required this.items, this.nextCursor});
  final List<PaymentProviderStatus> items;
  final String? nextCursor;
  factory PaymentProviderStatusPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("PaymentProviderStatusPage", json);
    return PaymentProviderStatusPage(
    items: (json["items"] as List<dynamic>).map((e) => PaymentProviderStatus.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("PaymentProviderStatusPage", json);
    return json;
  }
}

