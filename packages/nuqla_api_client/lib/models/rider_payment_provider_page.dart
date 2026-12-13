// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'rider_payment_provider.dart';
final class RiderPaymentProviderPage {
  const RiderPaymentProviderPage({required this.items, this.nextCursor});
  final List<RiderPaymentProvider> items;
  final String? nextCursor;
  factory RiderPaymentProviderPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RiderPaymentProviderPage", json);
    return RiderPaymentProviderPage(
    items: (json["items"] as List<dynamic>).map((e) => RiderPaymentProvider.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("RiderPaymentProviderPage", json);
    return json;
  }
}

