// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'refund.dart';
final class RefundPage {
  const RefundPage({required this.items, this.nextCursor});
  final List<Refund> items;
  final String? nextCursor;
  factory RefundPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RefundPage", json);
    return RefundPage(
    items: (json["items"] as List<dynamic>).map((e) => Refund.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("RefundPage", json);
    return json;
  }
}

