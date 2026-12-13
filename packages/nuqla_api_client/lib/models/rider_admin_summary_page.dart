// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
import 'rider_admin_summary.dart';
final class RiderAdminSummaryPage {
  const RiderAdminSummaryPage({required this.items, this.nextCursor});
  final List<RiderAdminSummary> items;
  final String? nextCursor;
  factory RiderAdminSummaryPage.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("RiderAdminSummaryPage", json);
    return RiderAdminSummaryPage(
    items: (json["items"] as List<dynamic>).map((e) => RiderAdminSummary.fromJson(e as Map<String, dynamic>)).toList(growable: false),
    nextCursor: json["nextCursor"] == null ? null : json["nextCursor"] as String,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "items": items.map((e) => e.toJson()).toList(growable: false),
    if (nextCursor != null) "nextCursor": nextCursor!,
  };
    WireValidator.requireValid("RiderAdminSummaryPage", json);
    return json;
  }
}

