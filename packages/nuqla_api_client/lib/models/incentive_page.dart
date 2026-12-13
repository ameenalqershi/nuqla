// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'incentive.dart';
final class IncentivePage {
  const IncentivePage({required this.items, this.nextCursor});
  final List<Incentive> items;
  final String? nextCursor;
  factory IncentivePage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("IncentivePage", json);
    return IncentivePage(
    items: (json["items"] as List<dynamic>).map((e) => Incentive.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("IncentivePage", json);
    return json;
  }
}

